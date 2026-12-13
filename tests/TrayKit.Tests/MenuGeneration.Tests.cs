namespace TrayKit.Tests;

public class MenuGenerationTests
{
    #region Wire Id Tests

    [Fact]
    public void Should_Use_Layout_Ids_When_First_Generation()
    {
        var generation = MenuGeneration.First(ThreeItems());

        Assert.Equal([1, 2, 3], WireIds(generation));
    }

    [Fact]
    public void Should_Keep_Root_Id_Zero_When_Menu_Changes()
    {
        var next = MenuGeneration.First(ThreeItems()).Next(TwoItems());

        Assert.Equal(MenuLayout.RootId, next.ToWire(MenuLayout.RootId));
        Assert.Equal(MenuLayout.RootId, next.FromWire(MenuLayout.RootId));
    }

    [Fact]
    public void Should_Not_Reuse_Any_Item_Id_When_Menu_Changes()
    {
        var first = MenuGeneration.First(ThreeItems());
        var second = first.Next(TwoItems());
        var third = second.Next(ThreeItems());

        Assert.Empty(WireIds(first).Intersect(WireIds(second)));
        Assert.Empty(WireIds(second).Intersect(WireIds(third)));
        Assert.Empty(WireIds(first).Intersect(WireIds(third)));
    }

    [Fact]
    public void Should_Map_Back_To_Layout_Id_When_Wire_Id_Is_Current()
    {
        var generation = MenuGeneration.First(ThreeItems()).Next(TwoItems());

        Assert.Equal(2, generation.FromWire(generation.ToWire(2)));
    }

    [Fact]
    public void Should_Reject_Wire_Id_When_It_Belongs_To_An_Earlier_Generation()
    {
        var first = MenuGeneration.First(ThreeItems());
        var second = first.Next(ThreeItems());

        Assert.All(WireIds(first), id => Assert.Null(second.FromWire(id)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    [InlineData(int.MaxValue)]
    public void Should_Reject_Wire_Id_When_Outside_The_Layout(int wireId)
    {
        var generation = MenuGeneration.First(ThreeItems());

        Assert.Null(generation.FromWire(wireId));
    }

    #endregion

    #region Revision Tests

    [Fact]
    public void Should_Increment_Revision_When_Menu_Changes()
    {
        var first = MenuGeneration.First(ThreeItems());

        var next = first.Next(TwoItems());

        Assert.Equal(first.Revision + 1, next.Revision);
    }

    #endregion

    #region Test Helpers

    private static MenuLayout ThreeItems() =>
        MenuLayout.Build([new MenuTitle("Title"), new MenuItem("A", NoOp), new MenuItem("B", NoOp)]);

    private static MenuLayout TwoItems() =>
        MenuLayout.Build([new MenuTitle("Title"), new MenuItem("A", NoOp)]);

    private static int[] WireIds(MenuGeneration generation) =>
        Enumerable.Range(1, generation.Layout.Count - 1).Select(generation.ToWire).ToArray();

    private static void NoOp() { }

    #endregion
}
