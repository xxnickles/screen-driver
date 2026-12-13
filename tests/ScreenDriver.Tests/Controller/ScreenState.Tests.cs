using ScreenDriver.Controller;

namespace ScreenDriver.Tests.Controller;

public class BrightnessTests
{
    #region FromPercent Tests

    [Theory]
    [InlineData(5)]
    [InlineData(50)]
    [InlineData(100)]
    public void Should_Keep_Percent_When_Within_Range(int percent)
    {
        var brightness = Brightness.FromPercent(percent);

        Assert.Equal(percent, brightness.Percent);
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-10)]
    [InlineData(0)]
    [InlineData(4)]
    public void Should_Clamp_To_Minimum_When_Below_Range(int percent)
    {
        var brightness = Brightness.FromPercent(percent);

        Assert.Equal(Brightness.MinPercent, brightness.Percent);
    }

    [Theory]
    [InlineData(101)]
    [InlineData(int.MaxValue)]
    public void Should_Clamp_To_Maximum_When_Above_Range(int percent)
    {
        var brightness = Brightness.FromPercent(percent);

        Assert.Equal(Brightness.MaxPercent, brightness.Percent);
    }

    [Fact]
    public void Should_Be_Equal_When_Percent_Is_The_Same()
    {
        Assert.Equal(Brightness.FromPercent(50), Brightness.FromPercent(50));
        Assert.Equal(Brightness.Full, Brightness.FromPercent(100));
    }

    #endregion

    #region ToDeviceLevel Tests

    [Theory]
    [InlineData(100, 0)]
    [InlineData(75, 64)]
    [InlineData(50, 128)]
    [InlineData(25, 191)]
    [InlineData(5, 242)]
    public void Should_Map_To_Inverted_Device_Level_When_Converted(int percent, byte expected)
    {
        var level = Brightness.FromPercent(percent).ToDeviceLevel();

        Assert.Equal(expected, level);
    }

    #endregion
}
