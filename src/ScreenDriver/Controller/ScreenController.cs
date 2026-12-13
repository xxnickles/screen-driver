using ScreenDriver.Controller.Commands;
using ScreenDriver.Controller.Events;
using ScreenDriver.Device;
using ScreenDriver.Themes;

namespace ScreenDriver.Controller;

/// <summary>
/// Top-level coordinator that owns device lifecycle, command queue, and widget scheduling.
/// Handles disconnect detection (via queue event) and auto-reconnect via DeviceScanner.
/// External code can submit commands via EnqueueCommand.
/// </summary>
public sealed class ScreenController : IAsyncDisposable
{
    private static readonly TimeSpan ReconnectInterval = TimeSpan.FromSeconds(5);

    private readonly string? _fixedPort;
    private readonly ThemeRegistry _registry;
    private readonly EventBus _bus;
    private readonly ScreenCommandQueue _commandQueue;
    private WidgetScheduler _scheduler;
    private CancellationTokenSource? _cts;
    private ScreenDevice? _device;
    private volatile bool _reconnecting;
    private volatile Task _connectTask = Task.CompletedTask;
    private readonly Lock _stateLock = new();
    private volatile ScreenState _state;
    private readonly Dictionary<ScreenLayoutMode, string> _lastThemePerLayout = new();

    public ScreenState State => _state;

    /// <summary>Raised after <see cref="State"/> changes, on the thread that changed it.</summary>
    public event Action<ScreenState>? StateChanged;

    public string ActiveTheme => _state.Settings.Theme;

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
        _state = new ScreenState(
            new Disconnected(),
            new ScreenSettings(ScreenOn: true, Brightness.Full, orientation, theme));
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

    public void SetBrightness(Brightness brightness)
    {
        UpdateSettings(s => s with { Brightness = brightness });
        EnqueueCommand(new SetBrightnessCommand(brightness));
    }

    public void TurnScreenOn()
    {
        UpdateSettings(s => s with { ScreenOn = true });
        EnqueueCommand(new TurnOnScreenCommand());
    }

    public void TurnScreenOff()
    {
        UpdateSettings(s => s with { ScreenOn = false });
        EnqueueCommand(new TurnOffScreenCommand());
    }

    /// <summary>Starts the command queue and connects in the background; returns without waiting for the screen.</summary>
    public void Start(CancellationToken ct = default)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _commandQueue.Start(_cts.Token);

        _reconnecting = true;
        _connectTask = ConnectAndRun(_cts.Token);
    }

    public async Task Stop()
    {
        if (_cts is null) return;

        await _cts.CancelAsync();
        await _connectTask;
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
    /// Changes the screen orientation and switches to the target layout's last-used or preferred theme.
    /// Ignored while disconnected.
    /// </summary>
    public async Task SetOrientation(ScreenOrientation orientation)
    {
        if (_cts is null) return;

        if (_state.Connection is Disconnected)
        {
            _bus.Publish(new Warning("Controller", "Screen disconnected; orientation unchanged."));
            return;
        }

        if (orientation == _state.Settings.Orientation)
        {
            _bus.Publish(new Info("Controller", $"Already in {orientation} orientation."));
            return;
        }

        var layout = ScreenDevice.LayoutModeFor(orientation);

        // Remember current theme for the current layout before switching
        var currentLayout = ScreenDevice.LayoutModeFor(_state.Settings.Orientation);
        _lastThemePerLayout[currentLayout] = _state.Settings.Theme;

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
        UpdateSettings(s => s with { Orientation = orientation, Theme = targetTheme });

        _bus.Publish(new Info("Controller", $"Orientation changed to {orientation}, theme: '{targetTheme}'."));
    }

    /// <summary>
    /// Hot-swaps the active theme. Stops the scheduler, builds the new theme,
    /// clears the screen, and restarts the scheduler. Ignored while disconnected.
    /// </summary>
    public async Task SwapTheme(string name)
    {
        if (_cts is null) return;

        if (_state.Connection is Disconnected)
        {
            _bus.Publish(new Warning("Controller", "Screen disconnected; theme unchanged."));
            return;
        }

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
        _lastThemePerLayout[ScreenDevice.LayoutModeFor(_state.Settings.Orientation)] = name;
        UpdateSettings(s => s with { Theme = name });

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

    private void UpdateSettings(Func<ScreenSettings, ScreenSettings> change)
        => UpdateState(s => s with { Settings = change(s.Settings) });

    private WidgetScheduler CreateScheduler(Theme theme)
    {
        var scheduler = new WidgetScheduler(theme.Widgets, _bus);
        scheduler.FrameRendered += (zone, frame) =>
            EnqueueCommand(new DisplayBitmapCommand(zone, frame));
        return scheduler;
    }

    /// <summary>
    /// Polls for the screen until found, then opens and initializes it. Throws on cancellation.
    /// </summary>
    private async Task Connect(CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var port = _fixedPort ?? DeviceScanner.FindScreen();

            if (port is not null)
            {
                try
                {
                    var device = new ScreenDevice(port);
                    var sizeId = device.Initialize();
                    _bus.Publish(new Info("Controller", $"Screen connected on {port} (size ID: 0x{sizeId:X2})"));

                    device.SetOrientation(_state.Settings.Orientation);
                    device.FillScreen(0, 0, 0);

                    _device = device;
                    UpdateState(s => s with { Connection = new Connected(port) });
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
        UpdateState(s => s with { Connection = new Disconnected() });

        _connectTask = ConnectAndRun(_cts?.Token ?? CancellationToken.None);
    }

    /// <summary>Connects (polling until found), re-applies settings, and starts the widgets.</summary>
    private async Task ConnectAndRun(CancellationToken ct)
    {
        try
        {
            await _scheduler.Stop();
            await Connect(ct);
            ReapplySettings();

            _scheduler.Start(ct);
            _bus.Publish(new Info("Controller", "Widgets running."));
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

    /// <summary>Queues brightness and on/off; must run after the device is assigned so later commands queue behind these.</summary>
    private void ReapplySettings()
    {
        var settings = _state.Settings;
        EnqueueCommand(new SetBrightnessCommand(settings.Brightness));
        // On/off last: untested whether SET_BRIGHTNESS re-enables a backlight that is off.
        EnqueueCommand(settings.ScreenOn ? new TurnOnScreenCommand() : new TurnOffScreenCommand());
    }
}