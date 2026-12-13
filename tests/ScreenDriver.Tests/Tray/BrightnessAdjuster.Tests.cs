using Microsoft.Extensions.Time.Testing;
using ScreenDriver.Controller;
using ScreenDriver.Tray;
using TrayKit;

namespace ScreenDriver.Tests.Tray;

public class BrightnessAdjusterTests
{
    private static readonly TimeSpan Interval = BrightnessAdjuster.DefaultInterval;

    #region Scroll Tests

    [Theory]
    [InlineData(ScrollDirection.Up, 55)]
    [InlineData(ScrollDirection.Down, 45)]
    public void Should_Apply_Immediately_When_First_Scroll(ScrollDirection direction, int expected)
    {
        using var harness = new Harness(startPercent: 50);

        harness.Adjuster.Scroll(direction);

        Assert.Equal([expected], harness.AppliedPercents);
    }

    [Theory]
    [InlineData(100, ScrollDirection.Up)]
    [InlineData(5, ScrollDirection.Down)]
    public void Should_Not_Apply_When_Already_At_Limit(int startPercent, ScrollDirection direction)
    {
        using var harness = new Harness(startPercent);

        harness.Adjuster.Scroll(direction);
        harness.Time.Advance(Interval);

        Assert.Empty(harness.AppliedPercents);
    }

    [Fact]
    public void Should_Apply_Only_Latest_When_Burst_Is_Within_Interval()
    {
        using var harness = new Harness(startPercent: 50);

        harness.Scroll(ScrollDirection.Up, times: 4);
        Assert.Equal([55], harness.AppliedPercents);

        harness.Time.Advance(Interval);
        Assert.Equal([55, 70], harness.AppliedPercents);
    }

    [Fact]
    public void Should_Stop_At_Limit_When_Burst_Overshoots()
    {
        using var harness = new Harness(startPercent: 90);

        harness.Scroll(ScrollDirection.Up, times: 5);
        harness.Time.Advance(Interval);

        Assert.Equal([95, 100], harness.AppliedPercents);
    }

    [Fact]
    public void Should_Not_Reapply_When_Burst_Returns_To_Last_Applied()
    {
        using var harness = new Harness(startPercent: 50);

        harness.Adjuster.Scroll(ScrollDirection.Up);
        harness.Adjuster.Scroll(ScrollDirection.Up);
        harness.Adjuster.Scroll(ScrollDirection.Down);
        harness.Time.Advance(Interval);

        Assert.Equal([55], harness.AppliedPercents);
    }

    [Fact]
    public void Should_Apply_At_Most_Once_Per_Interval_When_Burst_Is_Long()
    {
        using var harness = new Harness(startPercent: 5);
        var tick = Interval / 4;

        for (var i = 0; i < 12; i++)
        {
            harness.Adjuster.Scroll(ScrollDirection.Up);
            harness.Time.Advance(tick);
        }
        harness.Time.Advance(Interval);

        var gaps = harness.Applied.Zip(harness.Applied.Skip(1), (a, b) => b.At - a.At);
        Assert.All(gaps, gap => Assert.True(gap >= Interval, $"Applied {gap.TotalMilliseconds} ms apart"));
        Assert.Equal(65, harness.AppliedPercents.Last());
    }

    [Fact]
    public void Should_Start_From_Current_When_Idle_After_Cooldown()
    {
        using var harness = new Harness(startPercent: 50);
        harness.Adjuster.Scroll(ScrollDirection.Up);
        harness.Time.Advance(Interval);
        harness.Current = Brightness.FromPercent(25);

        harness.Adjuster.Scroll(ScrollDirection.Up);

        Assert.Equal([55, 30], harness.AppliedPercents);
    }

    #endregion

    #region Test Helpers

    private sealed class Harness : IDisposable
    {
        public Harness(int startPercent)
        {
            Current = Brightness.FromPercent(startPercent);
            Adjuster = new BrightnessAdjuster(() => Current, OnApply, Time, Interval);
        }

        public FakeTimeProvider Time { get; } = new();
        public BrightnessAdjuster Adjuster { get; }
        public Brightness Current { get; set; }
        public List<(DateTimeOffset At, Brightness Value)> Applied { get; } = [];
        public IEnumerable<int> AppliedPercents => Applied.Select(a => a.Value.Percent);

        public void Scroll(ScrollDirection direction, int times)
        {
            for (var i = 0; i < times; i++)
                Adjuster.Scroll(direction);
        }

        public void Dispose() => Adjuster.Dispose();

        private void OnApply(Brightness value)
        {
            Applied.Add((Time.GetUtcNow(), value));
            Current = value;
        }
    }

    #endregion
}
