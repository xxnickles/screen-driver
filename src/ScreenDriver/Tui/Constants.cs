namespace ScreenDriver.Tui;

internal static class Constants
{
    internal const string ScreenOrientationCommand = "Orientation";
    internal const string ScreenBrightnessCommand = "Brightness";
    internal const string ScreenThemeCommand = "Theme";
    internal const string ScreenOnCommand = "Screen On";
    internal const string ScreenOffCommand = "Screen Off";
    internal const string BackCommand = "Back to log";

    //Brightness
    internal static readonly Dictionary<string, int> BrightnessOptions = new()
    {
        {"100%", 100},
        {"75%", 75},
        {"50%", 50},
        {"25%", 25},
        {"5%", 5},
    };
    
}