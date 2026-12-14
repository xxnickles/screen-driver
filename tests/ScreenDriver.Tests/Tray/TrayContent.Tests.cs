using ScreenDriver.Controller;
using ScreenDriver.Device;
using ScreenDriver.Themes;
using ScreenDriver.Tray;
using TrayKit;

namespace ScreenDriver.Tests.Tray;

public class TrayContentTests
{
    private const string Port = "/dev/ttyACM0";
    private const string LandscapeTheme = "landscape";
    private const string OtherLandscapeTheme = "landscape-other";
    private const string PortraitTheme = "portrait";

    #region Icon Tests

    [Theory]
    [InlineData(true, true, "screendriver-connected.svg")]
    [InlineData(true, false, "screendriver-off.svg")]
    [InlineData(false, true, "screendriver-disconnected.svg")]
    [InlineData(false, false, "screendriver-disconnected.svg")]
    public void Should_Pick_Icon_When_State_Is_Given(bool connected, bool screenOn, string expectedFile)
    {
        var state = CreateState(connected, screenOn);

        var icon = Assert.IsType<CustomIcon>(TrayContent.IconFor(state));

        Assert.Equal(expectedFile, Path.GetFileName(icon.SvgPath));
        Assert.Equal(TrayContent.IconsRoot, Path.GetDirectoryName(icon.SvgPath));
    }

    #endregion

    #region ToolTip Tests

    [Fact]
    public void Should_Show_Brightness_And_Hints_When_Screen_Is_On()
    {
        var state = CreateState(percent: 75);

        var toolTip = TrayContent.ToolTipFor(state);

        Assert.Equal(new TrayToolTip("Brightness at 75%",
        [
            $"Connected on {Port} · {LandscapeTheme}",
            "Middle-click to turn the screen off",
            "Scroll to adjust brightness",
        ]), toolTip);
    }

    [Fact]
    public void Should_Show_Screen_Off_Without_Scroll_Hint_When_Screen_Is_Off()
    {
        var state = CreateState(screenOn: false);

        var toolTip = TrayContent.ToolTipFor(state);

        Assert.Equal(new TrayToolTip("Screen off",
        [
            $"Connected on {Port} · {LandscapeTheme}",
            "Middle-click to turn the screen on",
        ]), toolTip);
    }

    [Fact]
    public void Should_Show_Waiting_When_Disconnected()
    {
        var state = CreateState(connected: false);

        var toolTip = TrayContent.ToolTipFor(state);

        Assert.Equal(new TrayToolTip("Screen disconnected", ["Waiting for the device…"]), toolTip);
    }

    #endregion

    #region Notification Tests

    [Fact]
    public void Should_Announce_Port_When_Connected()
    {
        var (summary, body) = TrayContent.NotificationFor(new Connected(Port));

        Assert.Equal("Screen connected", summary);
        Assert.Equal($"Connected on {Port}", body);
    }

    [Fact]
    public void Should_Announce_Waiting_When_Disconnected()
    {
        var (summary, body) = TrayContent.NotificationFor(new Disconnected());

        Assert.Equal("Screen disconnected", summary);
        Assert.Equal("Waiting for the device…", body);
    }

    #endregion

    #region Menu Tests

    [Theory]
    [InlineData(true, "ScreenDriver — Connected on /dev/ttyACM0")]
    [InlineData(false, "ScreenDriver — Disconnected, searching…")]
    public void Should_Title_Menu_With_Connection_When_Built(bool connected, string expected)
    {
        var menu = BuildMenu(CreateState(connected));

        Assert.Equal(new MenuTitle(expected), menu[0]);
    }

    [Fact]
    public void Should_Disable_Controls_But_Keep_Quit_When_Disconnected()
    {
        var menu = BuildMenu(CreateState(connected: false));

        Assert.All(CheckItems(menu), item => Assert.False(item.Enabled, item.Label));
        Assert.False(Assert.IsType<MenuItem>(menu[1]).Enabled);
        Assert.True(Quit(menu).Enabled);
    }

    [Fact]
    public void Should_Enable_Controls_When_Connected()
    {
        var menu = BuildMenu(CreateState());

        Assert.All(CheckItems(menu), item => Assert.True(item.Enabled, item.Label));
        Assert.True(Assert.IsType<MenuItem>(menu[1]).Enabled);
    }

    [Fact]
    public void Should_Offer_Turn_Off_When_Screen_Is_On()
    {
        var menu = BuildMenu(CreateState(screenOn: true));

        Assert.Equal("Turn screen off", Assert.IsType<MenuItem>(menu[1]).Label);
    }

    [Fact]
    public void Should_Offer_Turn_On_When_Screen_Is_Off()
    {
        var menu = BuildMenu(CreateState(screenOn: false));

        Assert.Equal("Turn screen on", Assert.IsType<MenuItem>(menu[1]).Label);
    }

    [Fact]
    public void Should_Check_Matching_Preset_When_Brightness_Is_A_Preset()
    {
        var menu = BuildMenu(CreateState(percent: 75));

        Assert.Equal(["75%"], CheckedLabels(SubMenu(menu, "Brightness")));
    }

    [Fact]
    public void Should_Check_No_Preset_When_Brightness_Is_Between_Presets()
    {
        var menu = BuildMenu(CreateState(percent: 60));

        Assert.Empty(CheckedLabels(SubMenu(menu, "Brightness")));
    }

    [Fact]
    public void Should_Check_Active_Orientation_When_Built()
    {
        var menu = BuildMenu(CreateState(orientation: ScreenOrientation.ReverseLandscape));

        Assert.Equal(["Reverse landscape"], CheckedLabels(SubMenu(menu, "Orientation")));
    }

    [Fact]
    public void Should_List_Only_Current_Layout_Themes_And_Check_Active_When_Landscape()
    {
        var menu = BuildMenu(CreateState(theme: OtherLandscapeTheme));

        var themes = SubMenu(menu, "Theme").Items.Cast<CheckItem>().ToArray();

        Assert.Equal([LandscapeTheme, OtherLandscapeTheme], themes.Select(t => t.Label));
        Assert.Equal([OtherLandscapeTheme], CheckedLabels(SubMenu(menu, "Theme")));
    }

    [Fact]
    public void Should_List_Portrait_Themes_When_Portrait()
    {
        var menu = BuildMenu(CreateState(orientation: ScreenOrientation.Portrait, theme: PortraitTheme));

        Assert.Equal([PortraitTheme], SubMenu(menu, "Theme").Items.Cast<CheckItem>().Select(t => t.Label));
    }

    #endregion

    #region Menu Click Tests

    [Fact]
    public void Should_Dispatch_ToggleScreen_When_Screen_On_Is_Clicked()
    {
        var dispatched = new List<TrayAction>();
        var menu = BuildMenu(CreateState(), dispatched.Add);

        Assert.IsType<MenuItem>(menu[1]).OnClick();

        Assert.Equal([new ToggleScreen()], dispatched);
    }

    [Fact]
    public void Should_Dispatch_SetBrightness_When_Preset_Is_Clicked()
    {
        var dispatched = new List<TrayAction>();
        var menu = BuildMenu(CreateState(), dispatched.Add);

        Item(SubMenu(menu, "Brightness"), "25%").OnClick();

        Assert.Equal([new SetBrightness(Brightness.FromPercent(25))], dispatched);
    }

    [Fact]
    public void Should_Dispatch_SetOrientation_When_Orientation_Is_Clicked()
    {
        var dispatched = new List<TrayAction>();
        var menu = BuildMenu(CreateState(), dispatched.Add);

        Item(SubMenu(menu, "Orientation"), "Portrait").OnClick();

        Assert.Equal([new SetOrientation(ScreenOrientation.Portrait)], dispatched);
    }

    [Fact]
    public void Should_Dispatch_SwapTheme_When_Theme_Is_Clicked()
    {
        var dispatched = new List<TrayAction>();
        var menu = BuildMenu(CreateState(), dispatched.Add);

        Item(SubMenu(menu, "Theme"), OtherLandscapeTheme).OnClick();

        Assert.Equal([new SwapTheme(OtherLandscapeTheme)], dispatched);
    }

    [Fact]
    public void Should_Dispatch_Quit_When_Quit_Is_Clicked()
    {
        var dispatched = new List<TrayAction>();
        var menu = BuildMenu(CreateState(), dispatched.Add);

        Quit(menu).OnClick();

        Assert.Equal([new Quit()], dispatched);
    }

    #endregion

    #region Test Helpers

    private sealed record TestTheme(ScreenLayoutMode Layout) : Theme(Layout, []);

    private static ScreenState CreateState(
        bool connected = true,
        bool screenOn = true,
        int percent = 100,
        ScreenOrientation orientation = ScreenOrientation.Landscape,
        string theme = LandscapeTheme) =>
        new(connected ? new Connected(Port) : new Disconnected(),
            new ScreenSettings(screenOn, Brightness.FromPercent(percent), orientation, theme));

    private static IReadOnlyList<MenuEntry> BuildMenu(ScreenState state, Action<TrayAction>? dispatch = null)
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

        return TrayContent.MenuFor(state, registry, dispatch ?? (_ => { }));
    }

    private static SubMenu SubMenu(IReadOnlyList<MenuEntry> menu, string label) =>
        menu.OfType<SubMenu>().Single(m => m.Label == label);

    private static CheckItem Item(SubMenu subMenu, string label) =>
        subMenu.Items.Cast<CheckItem>().Single(i => i.Label == label);

    private static MenuItem Quit(IReadOnlyList<MenuEntry> menu) =>
        menu.OfType<MenuItem>().Single(i => i.Label == "Quit");

    private static IEnumerable<string> CheckedLabels(SubMenu subMenu) =>
        subMenu.Items.Cast<CheckItem>().Where(i => i.Checked).Select(i => i.Label);

    private static IEnumerable<CheckItem> CheckItems(IReadOnlyList<MenuEntry> menu) =>
        menu.SelectMany(entry => entry switch
        {
            SubMenu sub => sub.Items.OfType<CheckItem>(),
            CheckItem item => [item],
            _ => [],
        });

    #endregion
}
