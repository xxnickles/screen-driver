using Tmds.DBus.Protocol;

namespace TrayKit.Tests;

public class MenuHandlerTests
{
    #region Describe Tests

    [Fact]
    public void Should_Describe_Root_As_SubMenu_Container()
    {
        var props = MenuHandler.Describe(new RootNode());

        Assert.Equal(Props(("children-display", "submenu")), props);
    }

    [Fact]
    public void Should_Describe_Title_With_Kde_Title_Flag()
    {
        var props = MenuHandler.Describe(new TitleNode("ScreenDriver"));

        Assert.Equal(Props(("label", "ScreenDriver"), ("x-kde-title", true)), props);
    }

    [Fact]
    public void Should_Send_Only_Label_When_Item_Is_Enabled_Without_Icon()
    {
        var props = MenuHandler.Describe(new ItemNode("Quit", true, null));

        Assert.Equal(Props(("label", "Quit")), props);
    }

    [Fact]
    public void Should_Send_Enabled_And_Icon_When_Item_Is_Disabled_With_Icon()
    {
        var props = MenuHandler.Describe(new ItemNode("Quit", false, "application-exit"));

        Assert.Equal(Props(("label", "Quit"), ("enabled", false), ("icon-name", "application-exit")), props);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void Should_Describe_Checkmark_State_When_Node_Is_CheckNode(bool isChecked, int toggleState)
    {
        var props = MenuHandler.Describe(new CheckNode("Screen on", true, isChecked));

        Assert.Equal(Props(("label", "Screen on"), ("toggle-type", "checkmark"), ("toggle-state", toggleState)), props);
    }

    [Fact]
    public void Should_Send_Enabled_When_CheckNode_Is_Disabled()
    {
        var props = MenuHandler.Describe(new CheckNode("Screen on", false, false));

        Assert.Equal(VariantValue.Bool(false), props["enabled"]);
    }

    [Fact]
    public void Should_Describe_SubMenu_With_Children_Display()
    {
        var props = MenuHandler.Describe(new SubMenuNode("Brightness"));

        Assert.Equal(Props(("label", "Brightness"), ("children-display", "submenu")), props);
    }

    [Fact]
    public void Should_Describe_Separator_By_Type_Only()
    {
        var props = MenuHandler.Describe(new SeparatorNode());

        Assert.Equal(Props(("type", "separator")), props);
    }

    [Theory]
    [InlineData("band_maid", "band__maid")]
    [InlineData("a__b", "a____b")]
    [InlineData("_", "__")]
    [InlineData("plain", "plain")]
    public void Should_Escape_Underscores_When_Label_Contains_Them(string label, string expected)
    {
        Assert.All<MenuNode>(
            [new TitleNode(label), new ItemNode(label, true, null), new CheckNode(label, true, false), new SubMenuNode(label)],
            node => Assert.Equal(VariantValue.String(expected), MenuHandler.Describe(node)["label"]));
    }

    #endregion

    #region Test Helpers

    private static Dictionary<string, VariantValue> Props(params (string Key, VariantValue Value)[] entries) =>
        entries.ToDictionary(e => e.Key, e => e.Value);

    #endregion
}
