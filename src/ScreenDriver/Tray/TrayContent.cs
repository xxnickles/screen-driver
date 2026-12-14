using ScreenDriver.Controller;
using ScreenDriver.Device;
using ScreenDriver.Themes;
using TrayKit;

namespace ScreenDriver.Tray;

/// <summary>Maps <see cref="ScreenState"/> to what the tray shows; menu clicks only dispatch <see cref="TrayAction"/>s.</summary>
public static class TrayContent
{
    public const string AppTitle = "ScreenDriver";

    /// <summary>Stable across runs: Plasma keys the icon's shown/hidden setting on it.</summary>
    public const string TrayId = "screendriver";

    public static readonly string IconsRoot = Path.Combine(AppContext.BaseDirectory, "icons");

    public static readonly int[] BrightnessPresets = [100, 75, 50, 25, 5];

    private static readonly (ScreenOrientation Value, string Label)[] Orientations =
    [
        (ScreenOrientation.Landscape, "Landscape"),
        (ScreenOrientation.ReverseLandscape, "Reverse landscape"),
        (ScreenOrientation.Portrait, "Portrait"),
        (ScreenOrientation.ReversePortrait, "Reverse portrait"),
    ];

    public static TrayIconOptions OptionsFor(ScreenState state) =>
        new(TrayId, AppTitle, IconFor(state), ToolTipFor(state));

    public static TrayImage IconFor(ScreenState state)
    {
        var file = state.Connection switch
        {
            Disconnected => "screendriver-disconnected.svg",
            Connected when state.Settings.ScreenOn => "screendriver-connected.svg",
            Connected => "screendriver-off.svg",
        };
        return new CustomIcon(Path.Combine(IconsRoot, file));
    }

    public static TrayToolTip ToolTipFor(ScreenState state) => state.Connection switch
    {
        Disconnected => new TrayToolTip("Screen disconnected", ["Waiting for the device…"]),
        Connected connected when state.Settings.ScreenOn => new TrayToolTip(
            $"Brightness at {state.Settings.Brightness.Percent}%",
            [Summary(connected, state.Settings), "Middle-click to turn the screen off", "Scroll to adjust brightness"]),
        Connected connected => new TrayToolTip(
            "Screen off",
            [Summary(connected, state.Settings), "Middle-click to turn the screen on"]),
    };

    /// <summary>Summary and body for a notification announcing <paramref name="connection"/>.</summary>
    public static (string Summary, string Body) NotificationFor(ConnectionState connection) => connection switch
    {
        Connected { Port: var port } => ("Screen connected", $"Connected on {port}"),
        Disconnected => ("Screen disconnected", "Waiting for the device…"),
    };

    /// <summary>Controls are disabled while disconnected; Quit always works.</summary>
    public static IReadOnlyList<MenuEntry> MenuFor(ScreenState state, ThemeRegistry registry, Action<TrayAction> dispatch)
    {
        var settings = state.Settings;
        var enabled = state.Connection is Connected;
        var title = state.Connection switch
        {
            Connected { Port: var port } => $"{AppTitle} — Connected on {port}",
            Disconnected => $"{AppTitle} — Disconnected, searching…",
        };
        var themes = registry.GetThemesForLayout(ScreenDevice.LayoutModeFor(settings.Orientation));

        return
        [
            new MenuTitle(title),
            new MenuItem(
                settings.ScreenOn ? "Turn screen off" : "Turn screen on",
                () => dispatch(new ToggleScreen()),
                enabled),
            new SubMenu("Brightness",
            [
                .. BrightnessPresets.Select(percent => new CheckItem(
                    $"{percent}%",
                    settings.Brightness.Percent == percent,
                    () => dispatch(new SetBrightness(Brightness.FromPercent(percent))),
                    enabled)),
            ]),
            new SubMenu("Orientation",
            [
                .. Orientations.Select(o => new CheckItem(
                    o.Label,
                    settings.Orientation == o.Value,
                    () => dispatch(new SetOrientation(o.Value)),
                    enabled)),
            ]),
            new SubMenu("Theme",
            [
                .. themes.Select(theme => new CheckItem(
                    theme,
                    theme == settings.Theme,
                    () => dispatch(new SwapTheme(theme)),
                    enabled)),
            ]),
            new Separator(),
            new MenuItem("Quit", () => dispatch(new Quit()), Icon: new ThemeIcon("application-exit")),
        ];
    }

    private static string Summary(Connected connected, ScreenSettings settings) =>
        $"Connected on {connected.Port} · {settings.Theme}";
}
