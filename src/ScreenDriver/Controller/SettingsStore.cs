using System.Text.Json;
using System.Text.Json.Serialization;
using ScreenDriver.Controller.Events;
using ScreenDriver.Device;
using ScreenDriver.Themes;

namespace ScreenDriver.Controller;

/// <summary>
/// Persists brightness, orientation and theme between runs; the screen always starts on.
/// Load always returns usable settings, falling back field by field to defaults.
/// </summary>
public sealed class SettingsStore(string path, EventBus bus)
{
    private const string Source = "Settings";

    private readonly Lock _lock = new();
    private SavedSettings? _lastSaved;

    /// <summary><c>$XDG_STATE_HOME/screendriver/state.json</c>, or under <c>~/.local/state</c> when unset.</summary>
    public static string DefaultPath()
    {
        var stateHome = Environment.GetEnvironmentVariable("XDG_STATE_HOME") is { Length: > 0 } configured
            ? configured
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state");
        return Path.Combine(stateHome, "screendriver", "state.json");
    }

    public ScreenSettings Load(ThemeRegistry registry)
    {
        var settings = ToSettings(Read(), registry);
        lock (_lock)
            _lastSaved = SavedSettings.From(settings);
        return settings;
    }

    /// <summary>Writes atomically, skipping settings equal to the last saved; failures are published, never thrown.</summary>
    public void Save(ScreenSettings settings)
    {
        var saved = SavedSettings.From(settings);
        lock (_lock)
        {
            if (saved == _lastSaved)
                return;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var temp = path + ".tmp";
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(saved, SettingsJsonContext.Default.SavedSettings));
                File.Move(temp, path, overwrite: true);
                _lastSaved = saved;
            }
            catch (Exception ex)
            {
                bus.Publish(new Warning(Source, $"Could not save {path}: {ex.Message}"));
            }
        }
    }

    private SavedSettings? Read()
    {
        if (!File.Exists(path))
            return null;

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllBytes(path), SettingsJsonContext.Default.SavedSettings);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            bus.Publish(new Warning(Source, $"Ignoring unreadable {path}: {ex.Message}"));
            return null;
        }
    }

    private static ScreenSettings ToSettings(SavedSettings? saved, ThemeRegistry registry)
    {
        var brightness = saved?.BrightnessPercent is { } percent ? Brightness.FromPercent(percent) : Brightness.Full;

        // IsDefined: TryParse also accepts any number, e.g. "7".
        var orientation = Enum.TryParse<ScreenOrientation>(saved?.Orientation, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : ScreenOrientation.Landscape;

        var layout = ScreenDevice.LayoutModeFor(orientation);
        var theme = saved?.Theme is { } name && registry.GetThemesForLayout(layout).Contains(name)
            ? name
            : registry.GetPreferredTheme(layout);

        return new ScreenSettings(ScreenOn: true, brightness, orientation, theme);
    }
}

/// <summary>On-disk shape; fields are nullable because the file may be hand-edited or from an older version.</summary>
internal sealed record SavedSettings(int? BrightnessPercent, string? Orientation, string? Theme)
{
    public static SavedSettings From(ScreenSettings settings) =>
        new(settings.Brightness.Percent, settings.Orientation.ToString(), settings.Theme);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(SavedSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
