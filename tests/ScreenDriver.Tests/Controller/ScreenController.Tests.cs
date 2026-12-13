using ScreenDriver.Controller;
using ScreenDriver.Controller.Events;
using ScreenDriver.Device;
using ScreenDriver.Themes;

namespace ScreenDriver.Tests.Controller;

public class ScreenControllerTests
{
    private const string LandscapeTheme = "landscape";
    private const string OtherLandscapeTheme = "landscape-other";
    private const string PortraitTheme = "portrait";
    private const string MissingPort = "/nonexistent/screendriver-test";

    #region Initial State Tests

    [Fact]
    public async Task Should_Start_Disconnected_With_Full_Brightness_When_Constructed()
    {
        await using var controller = CreateController(ScreenLayoutMode.Landscape);

        var expected = new ScreenState(
            new Disconnected(),
            new ScreenSettings(true, Brightness.Full, ScreenOrientation.Landscape, LandscapeTheme));
        Assert.Equal(expected, controller.State);
    }

    [Fact]
    public async Task Should_Use_Preferred_Theme_And_Portrait_When_Started_In_Portrait()
    {
        await using var controller = CreateController(ScreenLayoutMode.Portrait);

        Assert.Equal(ScreenOrientation.Portrait, controller.State.Settings.Orientation);
        Assert.Equal(PortraitTheme, controller.State.Settings.Theme);
    }

    #endregion

    #region Settings Tests

    [Fact]
    public async Task Should_Update_State_And_Raise_Once_When_Brightness_Changes()
    {
        await using var controller = CreateController(ScreenLayoutMode.Landscape);
        var raised = RecordStateChanges(controller);

        controller.SetBrightness(Brightness.FromPercent(25));

        Assert.Equal(25, controller.State.Settings.Brightness.Percent);
        var state = Assert.Single(raised);
        Assert.Equal(controller.State, state);
    }

    [Fact]
    public async Task Should_Not_Raise_When_Brightness_Is_Unchanged()
    {
        await using var controller = CreateController(ScreenLayoutMode.Landscape);
        var raised = RecordStateChanges(controller);

        controller.SetBrightness(Brightness.Full);

        Assert.Empty(raised);
    }

    [Fact]
    public async Task Should_Track_Off_Then_On_When_Screen_Is_Toggled()
    {
        await using var controller = CreateController(ScreenLayoutMode.Landscape);
        var raised = RecordStateChanges(controller);

        controller.TurnScreenOff();
        controller.TurnScreenOn();

        Assert.Equal([false, true], raised.Select(s => s.Settings.ScreenOn));
    }

    [Fact]
    public async Task Should_Not_Raise_When_Screen_Is_Already_On()
    {
        await using var controller = CreateController(ScreenLayoutMode.Landscape);
        var raised = RecordStateChanges(controller);

        controller.TurnScreenOn();

        Assert.Empty(raised);
    }

    [Fact]
    public async Task Should_Keep_Brightness_When_Screen_Is_Turned_Off()
    {
        await using var controller = CreateController(ScreenLayoutMode.Landscape);
        controller.SetBrightness(Brightness.FromPercent(50));

        controller.TurnScreenOff();

        Assert.Equal(50, controller.State.Settings.Brightness.Percent);
    }

    #endregion

    #region Disconnected Guard Tests

    [Fact]
    public async Task Should_Keep_Orientation_And_Warn_When_Disconnected()
    {
        var bus = new EventBus();
        await using var controller = CreateController(ScreenLayoutMode.Landscape, bus);
        controller.Start(TestContext.Current.CancellationToken);
        var before = controller.State;

        await controller.SetOrientation(ScreenOrientation.Portrait);

        Assert.Equal(before, controller.State);
        Assert.IsType<Disconnected>(controller.State.Connection);
        await AssertWarningPublished(bus);
    }

    [Fact]
    public async Task Should_Keep_Theme_And_Warn_When_Disconnected()
    {
        var bus = new EventBus();
        await using var controller = CreateController(ScreenLayoutMode.Landscape, bus);
        controller.Start(TestContext.Current.CancellationToken);
        var before = controller.State;

        await controller.SwapTheme(OtherLandscapeTheme);

        Assert.Equal(before, controller.State);
        await AssertWarningPublished(bus);
    }

    [Fact]
    public async Task Should_Stop_Cleanly_When_Screen_Was_Never_Found()
    {
        var controller = CreateController(ScreenLayoutMode.Landscape);
        controller.Start(TestContext.Current.CancellationToken);

        var stop = controller.Stop();

        Assert.Same(stop, await Task.WhenAny(stop, Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken)));
        await stop;
    }

    #endregion

    #region Test Helpers

    private sealed record TestTheme(ScreenLayoutMode Layout) : Theme(Layout, []);

    private static ScreenController CreateController(ScreenLayoutMode startLayout, EventBus? bus = null)
    {
        var registry = new ThemeRegistry(
            new Dictionary<string, (ScreenLayoutMode, Func<Theme>)>
            {
                [LandscapeTheme] = (ScreenLayoutMode.Landscape, () => new TestTheme(ScreenLayoutMode.Landscape)),
                [OtherLandscapeTheme] = (ScreenLayoutMode.Landscape, () => new TestTheme(ScreenLayoutMode.Landscape)),
                [PortraitTheme] = (ScreenLayoutMode.Portrait, () => new TestTheme(ScreenLayoutMode.Portrait)),
            },
            new Dictionary<ScreenLayoutMode, string>
            {
                [ScreenLayoutMode.Landscape] = LandscapeTheme,
                [ScreenLayoutMode.Portrait] = PortraitTheme,
            });

        return new ScreenController(registry, bus ?? new EventBus(), startLayout, MissingPort);
    }

    private static List<ScreenState> RecordStateChanges(ScreenController controller)
    {
        var raised = new List<ScreenState>();
        controller.StateChanged += raised.Add;
        return raised;
    }

    private static async Task AssertWarningPublished(EventBus bus)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));

        try
        {
            await foreach (var e in bus.ReadAllAsync(timeout.Token))
            {
                if (e is Warning { Source: "Controller" })
                    return;
            }
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
        }

        Assert.Fail("No Controller warning was published.");
    }

    #endregion
}
