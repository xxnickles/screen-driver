namespace TrayKit;

/// <summary>What the host renders for one dbusmenu item; children live in <see cref="MenuLayout"/> so record equality stays by value.</summary>
internal closed record MenuNode;
internal sealed record RootNode : MenuNode;
internal sealed record TitleNode(string Label) : MenuNode;
internal sealed record ItemNode(string Label, bool Enabled, string? IconName) : MenuNode;
internal sealed record CheckNode(string Label, bool Enabled, bool Checked) : MenuNode;
internal sealed record SubMenuNode(string Label) : MenuNode;
internal sealed record SeparatorNode : MenuNode;

/// <summary>A menu flattened to dbusmenu ids: 0 is the root and entries take ids depth-first from 1, so identical menus get identical ids.</summary>
internal sealed class MenuLayout
{
    public const int RootId = 0;

    private readonly MenuNode[] _nodes;
    private readonly int[][] _children;
    private readonly Dictionary<int, Action> _handlers;

    private MenuLayout(MenuNode[] nodes, int[][] children, Dictionary<int, Action> handlers)
    {
        _nodes = nodes;
        _children = children;
        _handlers = handlers;
    }

    public static MenuLayout Build(IReadOnlyList<MenuEntry> menu)
    {
        List<MenuNode> nodes = [new RootNode()];
        List<int[]> children = [[]];
        Dictionary<int, Action> handlers = [];
        children[RootId] = AddEntries(menu, nodes, children, handlers);
        return new MenuLayout([.. nodes], [.. children], handlers);
    }

    public bool TryGetNode(int id, out MenuNode node)
    {
        var found = id >= 0 && id < _nodes.Length;
        node = found ? _nodes[id] : null!;
        return found;
    }

    /// <summary>Child ids of <paramref name="id"/>; empty for unknown ids.</summary>
    public ReadOnlySpan<int> ChildrenOf(int id) => id >= 0 && id < _children.Length ? _children[id] : [];

    public bool TryGetHandler(int id, out Action onClick) => _handlers.TryGetValue(id, out onClick!);

    /// <summary>True when the host would render both layouts identically; click handlers are ignored.</summary>
    public bool LooksLike(MenuLayout other)
    {
        if (_nodes.Length != other._nodes.Length)
            return false;

        for (var id = 0; id < _nodes.Length; id++)
        {
            if (_nodes[id] != other._nodes[id] || !_children[id].AsSpan().SequenceEqual(other._children[id]))
                return false;
        }

        return true;
    }

    private static int[] AddEntries(
        IReadOnlyList<MenuEntry> entries, List<MenuNode> nodes, List<int[]> children, Dictionary<int, Action> handlers)
    {
        var ids = new int[entries.Count];
        for (var i = 0; i < entries.Count; i++)
        {
            var id = nodes.Count;
            ids[i] = id;
            nodes.Add(null!);
            children.Add([]);

            (MenuNode Node, Action? OnClick, IReadOnlyList<MenuEntry>? Items) mapped = entries[i] switch
            {
                MenuTitle title => (new TitleNode(title.Label), null, null),
                MenuItem item => (new ItemNode(item.Label, item.Enabled, item.Icon?.Name), item.OnClick, null),
                CheckItem check => (new CheckNode(check.Label, check.Enabled, check.Checked), check.OnClick, null),
                SubMenu sub => (new SubMenuNode(sub.Label), null, sub.Items),
                Separator => (new SeparatorNode(), null, null),
            };

            nodes[id] = mapped.Node;
            if (mapped.OnClick is not null)
                handlers[id] = mapped.OnClick;
            if (mapped.Items is not null)
                children[id] = AddEntries(mapped.Items, nodes, children, handlers);
        }

        return ids;
    }
}
