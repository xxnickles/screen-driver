using System.Threading.Channels;
using ScreenDriver.Controller;
using ScreenDriver.Controller.Events;
using ScreenDriver.Device;
using ScreenDriver.Themes;
using TrayKit;

namespace ScreenDriver.Tray;

public closed record TrayAction;

/// <summary>Toggles the screen; ignored while disconnected.</summary>
public sealed record ToggleScreen : TrayAction;

public sealed record SetBrightness(Brightness Brightness) : TrayAction;

public sealed record SetOrientation(ScreenOrientation Orientation) : TrayAction;

public sealed record SwapTheme(string Theme) : TrayAction;

public sealed record Quit : TrayAction;

/// <summary>
/// Keeps the tray in step with <see cref="ScreenController.State"/> and runs tray actions one at a time.
/// Does not own the <see cref="TrayIcon"/>: dispose this first, then the icon.
/// </summary>
public sealed class TrayPresenter : IAsyncDisposable
{
    private const string Source = "Tray";

    private readonly TrayIcon _tray;
    private readonly ScreenController _controller;
    private readonly ThemeRegistry _registry;
    private readonly EventBus _bus;
    private readonly BrightnessAdjuster _adjuster;
    private readonly Channel<TrayAction> _actions =
        Channel.CreateUnbounded<TrayAction>(new UnboundedChannelOptions { SingleReader = true });
    private readonly TaskCompletionSource _quit = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _renderLock = new();
    private readonly Task _actionLoop;
    private ConnectionState? _shownConnection;

    public TrayPresenter(TrayIcon tray, ScreenController controller, ThemeRegistry registry, EventBus bus, TimeProvider time)
    {
        _tray = tray;
        _controller = controller;
        _registry = registry;
        _bus = bus;
        _adjuster = new BrightnessAdjuster(
            () => controller.State.Settings.Brightness,
            controller.SetBrightness,
            time,
            BrightnessAdjuster.DefaultInterval);

        _tray.Scrolled += OnScrolled;
        _tray.MiddleClicked += OnMiddleClicked;
        _controller.StateChanged += OnStateChanged;
        Render();

        _actionLoop = Task.Run(RunActionsAsync);
    }

    /// <summary>Completes when Quit is picked from the menu.</summary>
    public Task QuitRequested => _quit.Task;

    public async ValueTask DisposeAsync()
    {
        _controller.StateChanged -= OnStateChanged;
        _tray.Scrolled -= OnScrolled;
        _tray.MiddleClicked -= OnMiddleClicked;

        _actions.Writer.TryComplete();
        await _actionLoop;
        _adjuster.Dispose();
    }

    private void Dispatch(TrayAction action) => _actions.Writer.TryWrite(action);

    private void OnMiddleClicked() => Dispatch(new ToggleScreen());

    // Matches the tooltip: scrolling is offered only while connected and on.
    private void OnScrolled(ScrollDirection direction)
    {
        var state = _controller.State;
        if (state.Connection is Connected && state.Settings.ScreenOn)
            _adjuster.Scroll(direction);
    }

    private void OnStateChanged(ScreenState _) => Render();

    /// <summary>Renders the controller's latest state, not the event's: events may arrive out of order.</summary>
    private void Render()
    {
        try
        {
            lock (_renderLock)
            {
                var state = _controller.State;
                _tray.SetIcon(TrayContent.IconFor(state));
                _tray.SetToolTip(TrayContent.ToolTipFor(state));
                _tray.SetMenu(TrayContent.MenuFor(state, _registry, Dispatch));

                var previous = _shownConnection;
                _shownConnection = state.Connection;
                if (previous is not null && previous != state.Connection)
                    _ = NotifyAsync(state);
            }
        }
        // Raised on controller threads (e.g. its connect loop); a tray failure must not reach them.
        catch (Exception ex)
        {
            _bus.Publish(new Error(Source, ex));
        }
    }

    private async Task NotifyAsync(ScreenState state)
    {
        var (summary, body) = TrayContent.NotificationFor(state.Connection);
        try
        {
            await _tray.NotifyAsync(summary, body, TrayContent.IconFor(state));
        }
        catch (Exception ex)
        {
            _bus.Publish(new Error(Source, ex));
        }
    }

    private async Task RunActionsAsync()
    {
        await foreach (var action in _actions.Reader.ReadAllAsync())
        {
            try
            {
                await ExecuteAsync(action);
            }
            catch (Exception ex)
            {
                _bus.Publish(new Error(Source, ex));
            }
        }
    }

    private Task ExecuteAsync(TrayAction action) => action switch
    {
        ToggleScreen => Run(TogglePower),
        SetBrightness(var brightness) => Run(() => _controller.SetBrightness(brightness)),
        SetOrientation(var orientation) => _controller.SetOrientation(orientation),
        SwapTheme(var theme) when theme == _controller.State.Settings.Theme => Task.CompletedTask,
        SwapTheme(var theme) => _controller.SwapTheme(theme),
        Quit => Run(() => _quit.TrySetResult()),
    };

    private void TogglePower()
    {
        var state = _controller.State;
        if (state.Connection is Disconnected) return;

        if (state.Settings.ScreenOn)
            _controller.TurnScreenOff();
        else
            _controller.TurnScreenOn();
    }

    private static Task Run(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}
