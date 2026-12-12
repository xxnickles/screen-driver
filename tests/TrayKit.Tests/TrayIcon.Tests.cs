namespace TrayKit.Tests;

public class TrayToolTipTests
{
    [Fact]
    public void Should_Be_Equal_When_Title_And_Lines_Match_In_Different_Lists()
    {
        var first = new TrayToolTip("Brightness at 50%", ["Connected", "Scroll to adjust"]);
        var second = new TrayToolTip("Brightness at 50%", new List<string> { "Connected", "Scroll to adjust" });

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void Should_Be_Equal_When_Both_Have_No_Lines()
    {
        Assert.Equal(new TrayToolTip("Screen off", []), new TrayToolTip("Screen off", new List<string>()));
    }

    [Theory]
    [MemberData(nameof(Differences))]
    public void Should_Not_Be_Equal_When_Title_Or_Lines_Differ(string difference, TrayToolTip other)
    {
        var toolTip = new TrayToolTip("Title", ["one", "two"]);

        Assert.False(toolTip == other, difference);
    }

    public static TheoryData<string, TrayToolTip> Differences() => new()
    {
        { "title", new TrayToolTip("Other", ["one", "two"]) },
        { "line text", new TrayToolTip("Title", ["one", "three"]) },
        { "line order", new TrayToolTip("Title", ["two", "one"]) },
        { "line count", new TrayToolTip("Title", ["one"]) },
    };

    [Fact]
    public void Should_Not_Be_Equal_When_Other_Is_Null()
    {
        Assert.False(new TrayToolTip("Title", []).Equals(null));
    }
}
