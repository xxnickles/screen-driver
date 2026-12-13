using ScreenDriver.Controller;
using ScreenDriver.Controller.Events;
using ScreenDriver.Device;
using ScreenDriver.Themes;

namespace ScreenDriver.Tests.Controller;

public sealed class SettingsStoreTests : IDisposable
{
    private const string LandscapeTheme = "landscape";
    private const string OtherLandscapeTheme = "landscape-other";
    private const string PortraitTheme = "portrait";

    private static readonly ScreenSettings Defaults =
        new(true, Brightness.Full, ScreenOrientation.Landscape, LandscapeTheme);

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("screendriver-tests-");
    private readonly EventBus _bus = new();

    private string StatePath => Path.Combine(_directory.FullName, "screendriver", "state.json");

    public void Dispose() => _directory.Delete(recursive: true);

    #region Save and Load Tests

    [Fact]
    public void Should_Restore_Brightness_Orientation_And_Theme_When_Saved()
    {
        var settings = new ScreenSettings(true, Brightness.FromPercent(40), ScreenOrientation.ReversePortrait, PortraitTheme);

        CreateStore().Save(settings);

        Assert.Equal(settings, CreateStore().Load(CreateRegistry()));
    }

    [Fact]
    public void Should_Start_On_When_Saved_While_Screen_Was_Off()
    {
        CreateStore().Save(Defaults with { ScreenOn = false, Brightness = Brightness.FromPercent(25) });

        var loaded = CreateStore().Load(CreateRegistry());

        Assert.True(loaded.ScreenOn);
        Assert.Equal(25, loaded.Brightness.Percent);
    }

    [Fact]
    public void Should_Create_Missing_Directory_When_Saving()
    {
        CreateStore().Save(Defaults with { Theme = OtherLandscapeTheme });

        Assert.True(File.Exists(StatePath));
    }

    [Fact]
    public void Should_Not_Write_When_Settings_Equal_Last_Saved()
    {
        var store = CreateStore();
        var settings = Defaults with { Brightness = Brightness.FromPercent(60) };
        store.Save(settings);
        File.Delete(StatePath);

        store.Save(settings);

        Assert.False(File.Exists(StatePath));
    }

    [Fact]
    public void Should_Not_Write_When_Settings_Equal_Loaded()
    {
        var store = CreateStore();
        var loaded = store.Load(CreateRegistry());

        store.Save(loaded);

        Assert.False(File.Exists(StatePath));
    }

    [Fact]
    public void Should_Not_Write_When_Only_Screen_On_Changed()
    {
        var store = CreateStore();
        var loaded = store.Load(CreateRegistry());

        store.Save(loaded with { ScreenOn = false });

        Assert.False(File.Exists(StatePath));
    }

    #endregion

    #region Load Fallback Tests

    [Fact]
    public void Should_Use_Defaults_When_File_Is_Missing()
    {
        var loaded = CreateStore().Load(CreateRegistry());

        Assert.Equal(Defaults, loaded);
    }

    [Fact]
    public async Task Should_Use_Defaults_And_Warn_When_File_Is_Corrupt()
    {
        WriteState("{ not json");

        var loaded = CreateStore().Load(CreateRegistry());

        Assert.Equal(Defaults, loaded);
        await AssertWarningPublished();
    }

    [Theory]
    [InlineData(500, 100)]
    [InlineData(-3, 5)]
    public void Should_Clamp_Brightness_When_Saved_Value_Is_Out_Of_Range(int saved, int expected)
    {
        WriteState($$"""{ "brightnessPercent": {{saved}}, "orientation": "Landscape", "theme": "{{LandscapeTheme}}" }""");

        var loaded = CreateStore().Load(CreateRegistry());

        Assert.Equal(expected, loaded.Brightness.Percent);
    }

    [Theory]
    [InlineData("Sideways")]
    [InlineData("7")]
    [InlineData("")]
    public void Should_Use_Landscape_When_Orientation_Is_Unknown(string orientation)
    {
        WriteState($$"""{ "brightnessPercent": 50, "orientation": "{{orientation}}", "theme": "{{LandscapeTheme}}" }""");

        var loaded = CreateStore().Load(CreateRegistry());

        Assert.Equal(ScreenOrientation.Landscape, loaded.Orientation);
        Assert.Equal(50, loaded.Brightness.Percent);
    }

    [Fact]
    public void Should_Use_Preferred_Theme_When_Saved_Theme_Is_Unknown()
    {
        WriteState("""{ "brightnessPercent": 50, "orientation": "Landscape", "theme": "removed-theme" }""");

        var loaded = CreateStore().Load(CreateRegistry());

        Assert.Equal(LandscapeTheme, loaded.Theme);
    }

    [Fact]
    public void Should_Use_Preferred_Layout_Theme_When_Saved_Theme_Belongs_To_Other_Layout()
    {
        WriteState($$"""{ "brightnessPercent": 50, "orientation": "Portrait", "theme": "{{OtherLandscapeTheme}}" }""");

        var loaded = CreateStore().Load(CreateRegistry());

        Assert.Equal(ScreenOrientation.Portrait, loaded.Orientation);
        Assert.Equal(PortraitTheme, loaded.Theme);
    }

    [Fact]
    public void Should_Use_Defaults_Per_Field_When_Fields_Are_Missing()
    {
        WriteState("{}");

        var loaded = CreateStore().Load(CreateRegistry());

        Assert.Equal(Defaults, loaded);
    }

    #endregion

    #region Test Helpers

    private sealed record TestTheme(ScreenLayoutMode Layout) : Theme(Layout, []);

    private SettingsStore CreateStore() => new(StatePath, _bus);

    private void WriteState(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
        File.WriteAllText(StatePath, json);
    }

    private static ThemeRegistry CreateRegistry() => new(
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

    private async Task AssertWarningPublished()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));

        try
        {
            await foreach (var e in _bus.ReadAllAsync(timeout.Token))
            {
                if (e is Warning { Source: "Settings" })
                    return;
            }
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
        }

        Assert.Fail("No Settings warning was published.");
    }

    #endregion
}
