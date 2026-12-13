using ScreenDriver.Controller.Commands;
using ScreenDriver.Controller.Events;
using ScreenDriver.Device;
using ScreenDriver.Themes;

namespace ScreenDriver.Controller;

/// <summary>Screen state as last requested; <see cref="Port"/> is null while disconnected.</summary>
public sealed record ScreenState(
    string? Port,
    bool ScreenOn,
    int BrightnessPercent,
    ScreenOrientation Orientation,
    string Theme)
{
    public bool IsConnected => Port is not null;
}

/// <summary>
/// Top-level coordinator that owns device lifecycle, command queue, and widget scheduling.
/// Handles disconnect detection (via queue event) and auto-reconnect via DeviceScanner.
/// External code can submit commands via EnqueueCommand.
/// </summary>
public sealed class ScreenController : IAsyncDisposable
{
    public const int MinBrightnessPercent = 5;
    public const int MaxBrightnessPercent = 100;

    private static readonly TimeSpan ReconnectInterval = TimeSpan.FromSeconds(5);

    private readonly string? _fixedPort;
    private readonly ThemeRegistry _registry;
    private readonly EventBus _bus;
    private readonly ScreenCommandQueue _commandQueue;
    private WidgetScheduler _scheduler;
    private CancellationTokenSource? _cts;
    private ScreenDevice? _device;
    private volatile bool _reconnecting;
    private readonly Lock _stateLock = new();
    private volatile ScreenState _state;
    private readonly Dictionary<ScreenLayoutMode, string> _lastThemePerLayout = new();

    public ScreenState State => _state;

    /// <summary>Raised after <see cref="State"/> changes, on the thread that changed it.</summary>
    public event Action<ScreenState>? StateChanged;

    public string ActiveTheme => _state.Theme;

    public ScreenController(
        ThemeRegistry registry,
        EventBus bus,
        ScreenLayoutMode startLayout = ScreenLayoutMode.Landscape,
        string? port = null)
    {
        _fixedPort = port;
        _registry = registry;
        var orientation = startLayout is ScreenLayoutMode.Landscape
            ? ScreenOrientation.Landscape
            : ScreenOrientation.Portrait;
        var theme = registry.GetPreferredTheme(startLayout);
        _state = new ScreenState(null, true, MaxBrightnessPercent, orientation, theme);
        _lastThemePerLayout[startLayout] = theme;
        _bus = bus;
        _commandQueue = new ScreenCommandQueue(() => _device, bus);
        _commandQueue.Disconnected += OnDisconnect;
        _scheduler = CreateScheduler(registry.Build(theme));
    }

    /// <summary>
    /// Submits a command to the processing queue.
    /// Commands are dropped if the screen is disconnected.
    /// </summary>
    public void EnqueueCommand(ScreenCommand command) => _commandQueue.Enqueue(command);

    /// <summary>Sets brightness in percent, clamped to 5–100.</summary>
    public void SetBrightness(int percent)
    {
        var clamped = Math.Clamp(percent, MinBrightnessPercent, MaxBrightnessPercent);
        UpdateState(s => s with { BrightnessPercent = clamped });
        EnqueueCommand(new SetBrightnessCommand(ToBrightnessLevel(clamped)));
    }

    public void TurnScreenOn()
    {
        UpdateState(s => s with { ScreenOn = true });
        EnqueueCommand(new TurnOnScreenCommand());
    }

    public void TurnScreenOff()
    {
        UpdateState(s => s with { ScreenOn = false });
        EnqueueCommand(new TurnOffScreenCommand());
    }

    /// <summary>Maps percent (clamped to 5–100) to the device's inverted level: 0 = brightest, 255 = dark.</summary>
    public static byte ToBrightnessLevel(int percent)
    {
        var clamped = Math.Clamp(percent, MinBrightnessPercent, MaxBrightnessPercent);
        return (byte)Math.Round((100 - clamped) * 255 / 100.0, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Connects to the screen (polling if not found), initializes, and starts
    /// the command queue and widget scheduler.
    /// </summary>
    public async Task StartAsync(CancellationToken ct = default)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        await Connect(_cts.Token);

        _commandQueue.Start(_cts.Token);
        _scheduler.Start(_cts.Token);

        _bus.Publish(new Info("Controller", "Widgets running."));
    }

    public async Task Stop()
    {
        if (_cts is null) return;

        await _cts.CancelAsync();
        await _scheduler.Stop();
        await _commandQueue.StopAsync();

        if (_device is not null)
        {
            try
            {
                _device.ScreenOff();
            }
            catch
            {
                /* device may already be gone */
            }

            _device.Dispose();
            _device = null;
        }

        _cts.Dispose();
        _cts = null;
    }

    public async ValueTask DisposeAsync() => await Stop();

    /// <summary>
    /// Changes the screen orientation. If the active theme doesn't support the
    /// target layout mode, publishes an error and fills the screen black.
    /// Otherwise stops the scheduler, sends the orientation command, rebuilds
    /// the theme, and restarts the scheduler.
    /// </summary>
    public async Task SetOrientation(ScreenOrientation orientation)
    {
        if (_cts is null) return;

        if (orientation == _state.Orientation)
        {
            _bus.Publish(new Info("Controller", $"Already in {orientation} orientation."));
            return;
        }

        var layout = ScreenDevice.LayoutModeFor(orientation);

        // Remember current theme for the current layout before switching
        var currentLayout = ScreenDevice.LayoutModeFor(_state.Orientation);
        _lastThemePerLayout[currentLayout] = _state.Theme;

        // Pick theme for the target layout: last-used > preferred
        var targetTheme = _lastThemePerLayout.TryGetValue(layout, out var last)
            ? last
            : _registry.GetPreferredTheme(layout);

        // Scheduler should be stopped before changing orientation, screen should be cleared
        await _scheduler.Stop();
        EnqueueCommand(new ClearScreenCommand());
        EnqueueCommand(new SetOrientationCommand(orientation));

        _lastThemePerLayout[layout] = targetTheme;
        _scheduler = CreateScheduler(_registry.Build(targetTheme));
        _scheduler.Start(_cts.Token);
        UpdateState(s => s with { Orientation = orientation, Theme = targetTheme });

        _bus.Publish(new Info("Controller", $"Orientation changed to {orientation}, theme: '{targetTheme}'."));
    }

    /// <summary>
    /// Hot-swaps the active theme. Stops the scheduler, builds the new theme,
    /// clears the screen, and restarts the scheduler. Device connection stays alive.
    /// </summary>
    public async Task SwapTheme(string name)
    {
        if (_cts is null) return;

        Theme theme;
        try
        {
            theme = _registry.Build(name);
        }
        catch (ArgumentException ex)
        {
            _bus.Publish(new Error("Controller", ex));
            return;
        }

        await _scheduler.Stop();

        EnqueueCommand(new FillScreenCommand(0, 0, 0));
        _scheduler = CreateScheduler(theme);
        _scheduler.Start(_cts.Token);
        _lastThemePerLayout[ScreenDevice.LayoutModeFor(_state.Orientation)] = name;
        UpdateState(s => s with { Theme = name });

        _bus.Publish(new Info("Controller", $"Theme switched to '{name}'."));
    }

    private void UpdateState(Func<ScreenState, ScreenState> change)
    {
        ScreenState next;
        lock (_stateLock)
        {
            var current = _state;
            next = change(current);
            if (next == current) return;
            _state = next;
        }

        StateChanged?.Invoke(next);
    }

    private WidgetScheduler CreateScheduler(Theme theme)
    {
        var scheduler = new WidgetScheduler(theme.Widgets, _bus);
        scheduler.FrameRendered += (zone, frame) =>
            EnqueueCommand(new DisplayBitmapCommand(zone, frame));
        return scheduler;
    }

    /// <summary>
    /// Polls for the screen until found, then opens and initializes it.
    /// </summary>
    private async Task Connect(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var port = _fixedPort ?? DeviceScanner.FindScreen();

            if (port is not null)
            {
                try
                {
                    var device = new ScreenDevice(port);
                    var sizeId = device.Initialize();
                    _bus.Publish(new Info("Controller", $"Screen connected on {port} (size ID: 0x{sizeId:X2})"));

                    device.SetBrightness(0);
                    device.SetOrientation(_state.Orientation);
                    device.FillScreen(0, 0, 0);

                    _device = device;
                    UpdateState(s => s with { Port = port });
                    // Success! Stop polling and return
                    return;
                }
                catch (Exception ex)
                {
                    _bus.Publish(new Error("Controller", ex));
                }
            }

            _bus.Publish(new Info("Controller", "Screen not found, retrying..."));
            await Task.Delay(ReconnectInterval, ct);
        }
    }

    private void OnDisconnect()
    {
        if (_reconnecting) return;
        _reconnecting = true;

        _bus.Publish(new Warning("Controller", "Screen disconnected. Reconnecting..."));

        // Dispose old device
        try
        {
            _device?.Dispose();
        }
        catch
        {
            /* already gone */
        }

        _device = null;
        UpdateState(s => s with { Port = null });

        // Fire-and-forget reconnect loop
        _ = Reconnect(_cts?.Token ?? CancellationToken.None);
    }

    private async Task Reconnect(CancellationToken ct)
    {
        try
        {
            await _scheduler.Stop();
            // Loops until the screen is connected or the app shutdown
            await Connect(ct);

            _bus.Publish(new Info("Controller", "Screen reconnected. Restarting scheduler."));
            _scheduler.Start(ct);
        }
        catch (OperationCanceledException)
        {
            // Shutting down — don't resume
        }
        finally
        {
            _reconnecting = false;
        }
    }
}