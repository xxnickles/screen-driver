namespace TrayKit.Tests;

public class MenuLayoutTests
{
    #region Build Tests

    [Fact]
    public void Should_Have_Only_A_Childless_Root_When_Menu_Is_Empty()
    {
        var layout = MenuLayout.Build([]);

        Assert.Equal(new RootNode(), layout.NodeAt(MenuLayout.RootId));
        Assert.True(layout.ChildrenOf(MenuLayout.RootId).IsEmpty);
        Assert.Null(layout.NodeAt(1));
    }

    [Fact]
    public void Should_Assign_Ids_Depth_First_When_Menu_Has_A_SubMenu()
    {
        var layout = MenuLayout.Build([
            new MenuTitle("Title"),
            new SubMenu("Sub", [new MenuItem("A", NoOp), new MenuItem("B", NoOp)]),
            new MenuItem("After", NoOp),
        ]);

        Assert.Equal([1, 2, 5], layout.ChildrenOf(MenuLayout.RootId).ToArray());
        Assert.Equal([3, 4], layout.ChildrenOf(2).ToArray());
        Assert.Equal(new ItemNode("A", true, null), layout.NodeAt(3));
        Assert.Equal(new ItemNode("After", true, null), layout.NodeAt(5));
    }

    [Fact]
    public void Should_Map_Each_Entry_Kind_To_Its_Node_When_Built()
    {
        var layout = MenuLayout.Build([
            new MenuTitle("Title"),
            new MenuItem("Quit", NoOp, Enabled: false, Icon: new ThemeIcon("application-exit")),
            new CheckItem("Screen on", true, NoOp),
            new SubMenu("Brightness", []),
            new Separator(),
        ]);

        Assert.Equal(new TitleNode("Title"), layout.NodeAt(1));
        Assert.Equal(new ItemNode("Quit", false, "application-exit"), layout.NodeAt(2));
        Assert.Equal(new CheckNode("Screen on", true, true), layout.NodeAt(3));
        Assert.Equal(new SubMenuNode("Brightness"), layout.NodeAt(4));
        Assert.Equal(new SeparatorNode(), layout.NodeAt(5));
    }

    [Fact]
    public void Should_Have_No_Children_When_SubMenu_Is_Empty()
    {
        var layout = MenuLayout.Build([new SubMenu("Empty", [])]);

        Assert.True(layout.ChildrenOf(1).IsEmpty);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(99)]
    public void Should_Return_Null_Node_When_Id_Is_Unknown(int id)
    {
        var layout = MenuLayout.Build([new Separator()]);

        Assert.Null(layout.NodeAt(id));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(99)]
    public void Should_Return_Empty_Children_When_Id_Is_Unknown(int id)
    {
        var layout = MenuLayout.Build([new Separator()]);

        Assert.True(layout.ChildrenOf(id).IsEmpty);
    }

    #endregion

    #region HandlerAt Tests

    [Fact]
    public void Should_Return_OnClick_When_Entry_Is_A_MenuItem_Or_CheckItem()
    {
        var clicked = new List<string>();
        var layout = MenuLayout.Build([
            new MenuItem("Item", () => clicked.Add("item")),
            new CheckItem("Check", false, () => clicked.Add("check")),
        ]);

        layout.HandlerAt(1)!.Invoke();
        layout.HandlerAt(2)!.Invoke();

        Assert.Equal(["item", "check"], clicked);
    }

    [Fact]
    public void Should_Return_Null_Handler_When_Entry_Is_Not_Clickable()
    {
        var layout = MenuLayout.Build([
            new MenuTitle("Title"),
            new SubMenu("Sub", []),
            new Separator(),
        ]);

        Assert.All([MenuLayout.RootId, 1, 2, 3], id => Assert.Null(layout.HandlerAt(id)));
    }

    [Fact]
    public void Should_Return_Null_Handler_When_Id_Is_Unknown()
    {
        var layout = MenuLayout.Build([new MenuItem("Item", NoOp)]);

        Assert.Null(layout.HandlerAt(99));
    }

    #endregion

    #region LooksLike Tests

    [Fact]
    public void Should_Look_Alike_When_Rebuilt_With_New_Handlers_And_Lists()
    {
        var first = MenuLayout.Build(SampleMenu(onClick: () => { }));
        var second = MenuLayout.Build(SampleMenu(onClick: () => { }));

        Assert.True(first.LooksLike(second));
    }

    [Theory]
    [MemberData(nameof(VisibleDifferences))]
    public void Should_Not_Look_Alike_When_A_Visible_Detail_Differs(string difference, MenuEntry[] before, MenuEntry[] after)
    {
        var layout = MenuLayout.Build(before);

        Assert.False(layout.LooksLike(MenuLayout.Build(after)), difference);
    }

    public static TheoryData<string, MenuEntry[], MenuEntry[]> VisibleDifferences() => new()
    {
        { "label", [new MenuItem("A", NoOp)], [new MenuItem("B", NoOp)] },
        { "enabled", [new MenuItem("A", NoOp)], [new MenuItem("A", NoOp, Enabled: false)] },
        { "icon", [new MenuItem("A", NoOp)], [new MenuItem("A", NoOp, Icon: new ThemeIcon("x"))] },
        { "checked", [new CheckItem("A", true, NoOp)], [new CheckItem("A", false, NoOp)] },
        { "entry kind", [new MenuItem("A", NoOp)], [new CheckItem("A", false, NoOp)] },
        { "entry added", [new MenuItem("A", NoOp)], [new MenuItem("A", NoOp), new Separator()] },
        {
            "same nodes, different nesting",
            [new SubMenu("S", [new MenuItem("A", NoOp)]), new MenuItem("B", NoOp)],
            [new SubMenu("S", [new MenuItem("A", NoOp), new MenuItem("B", NoOp)])]
        },
    };

    #endregion

    #region Test Helpers

    private static void NoOp()
    {
    }

    private static MenuEntry[] SampleMenu(Action onClick) =>
    [
        new MenuTitle("ScreenDriver"),
        new CheckItem("Screen on", true, onClick),
        new SubMenu("Brightness", [new CheckItem("100%", true, onClick), new CheckItem("50%", false, onClick)]),
        new Separator(),
        new MenuItem("Quit", onClick, Icon: new ThemeIcon("application-exit")),
    ];

    #endregion
}
