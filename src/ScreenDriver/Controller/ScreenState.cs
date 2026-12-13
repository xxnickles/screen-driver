using ScreenDriver.Device;

namespace ScreenDriver.Controller;

public sealed record ScreenState(ScreenConnection Connection, ScreenSettings Settings);

public closed record ScreenConnection;

public sealed record Connected(string Port) : ScreenConnection;

public sealed record Disconnected : ScreenConnection;

/// <summary>Requested screen settings; re-applied to the device on every connect.</summary>
public sealed record ScreenSettings(
    bool ScreenOn,
    Brightness Brightness,
    ScreenOrientation Orientation,
    string Theme);

/// <summary>Backlight brightness, always within 5–100%.</summary>
public sealed record Brightness
{
    public const int MinPercent = 5;
    public const int MaxPercent = 100;

    public static Brightness Full { get; } = new(MaxPercent);

    public int Percent { get; }

    private Brightness(int percent) => Percent = percent;

    /// <summary>Clamps to 5–100%.</summary>
    public static Brightness FromPercent(int percent) => new(Math.Clamp(percent, MinPercent, MaxPercent));

    /// <summary>Device level is inverted: 0 = brightest, 255 = dark.</summary>
    public byte ToDeviceLevel() => (byte)Math.Round((100 - Percent) * 255 / 100.0, MidpointRounding.AwayFromZero);
}
