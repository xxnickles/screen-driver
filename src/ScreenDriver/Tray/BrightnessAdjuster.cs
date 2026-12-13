using ScreenDriver.Controller;
using TrayKit;

namespace ScreenDriver.Tray;

/// <summary>
/// Turns scroll steps into brightness changes: the first change applies at once, later ones at most
/// once per interval with the latest value winning; a value equal to the last applied is never reapplied.
/// </summary>
public sealed class BrightnessAdjuster : IDisposable
{
    public const int StepPercent = 5;
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMilliseconds(100);

    private readonly Func<Brightness> _current;
    private readonly Action<Brightness> _apply;
    private readonly TimeSpan _interval;
    private readonly ITimer _timer;
    private readonly Lock _lock = new();
    private bool _coolingDown;
    private Brightness? _target;
    private Brightness? _lastApplied;

    public BrightnessAdjuster(
        Func<Brightness> current,
        Action<Brightness> apply,
        TimeProvider time,
        TimeSpan interval)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);

        _current = current;
        _apply = apply;
        _interval = interval;
        _timer = time.CreateTimer(_ => OnCooldownEnded(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Scroll(ScrollDirection direction)
    {
        lock (_lock)
        {
            // Mid-burst the pending target is the base; once idle, the controller's value is.
            var start = _coolingDown && _target is not null ? _target : _current();
            var step = direction is ScrollDirection.Up ? StepPercent : -StepPercent;
            var next = Brightness.FromPercent(start.Percent + step);
            if (next == start) return;

            _target = next;
            if (_coolingDown) return;

            Apply(next);
        }
    }

    public void Dispose() => _timer.Dispose();

    private void OnCooldownEnded()
    {
        lock (_lock)
        {
            if (_target is not null && _target != _lastApplied)
                Apply(_target);
            else
                _coolingDown = false;
        }
    }

    private void Apply(Brightness brightness)
    {
        _lastApplied = brightness;
        _apply(brightness);
        _coolingDown = true;
        _timer.Change(_interval, Timeout.InfiniteTimeSpan);
    }
}
