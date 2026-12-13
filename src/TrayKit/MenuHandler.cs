using Tmds.DBus.Protocol;
using TrayKit.DBus;

namespace TrayKit;

/// <summary>Serves <c>com.canonical.dbusmenu</c> from the current <see cref="MenuLayout"/>.</summary>
internal sealed class MenuHandler(DBusConnection connection)
    : DBusHandler(connection, MenuPath, handlesChildPaths: false, handleOnCapturedContext: false),
      IdbusmenuHandler, IdbusmenuProperties
{
    public const string MenuPath = "/MenuBar";

    private readonly Lock _gate = new();
    private MenuGeneration _current = MenuGeneration.First(MenuLayout.Build([]));

    /// <summary>Replaces the menu; emits LayoutUpdated only when the host would render something different.</summary>
    public void SetMenu(IReadOnlyList<MenuEntry> menu)
    {
        var layout = MenuLayout.Build(menu);
        uint revision;
        lock (_gate)
        {
            // Swapped even when unchanged (same ids): clicks must reach the newest OnClick handlers.
            if (layout.LooksLike(_current.Layout))
            {
                _current = _current with { Layout = layout };
                return;
            }

            _current = _current.Next(layout);
            revision = _current.Revision;
        }

        Connection.EmitLayoutUpdated(Path, revision, MenuLayout.RootId);
    }

    /// <summary>dbusmenu properties for a node; values equal to the protocol defaults are omitted.</summary>
    internal static Dictionary<string, VariantValue> Describe(MenuNode node) => node switch
    {
        RootNode => new() { ["children-display"] = "submenu" },
        TitleNode title => new() { ["label"] = Escape(title.Label), ["x-kde-title"] = true },
        ItemNode item => Labeled(item.Label, item.Enabled, iconName: item.IconName),
        CheckNode check => Labeled(check.Label, check.Enabled, toggleState: check.Checked ? 1 : 0),
        SubMenuNode sub => new() { ["label"] = Escape(sub.Label), ["children-display"] = "submenu" },
        SeparatorNode => new() { ["type"] = "separator" },
    };

    public ValueTask HandleGetPropertyAsync(IdbusmenuHandler.GetPropertyContext context) => context.Handle(this);

    public ValueTask HandleGetAllPropertiesAsync(IdbusmenuHandler.GetAllPropertiesContext context) => context.Handle(this);

    uint IdbusmenuProperties.Version => 3;
    string IdbusmenuProperties.TextDirection => "ltr";
    string IdbusmenuProperties.Status => "normal";
    string[] IdbusmenuProperties.IconThemePath => [];

    public ValueTask<(uint Revision, (int, Dictionary<string, VariantValue>, VariantValue[]) Layout)> GetLayoutAsync(
        int parentId, int recursionDepth, string[] propertyNames)
    {
        var current = Current();
        if (current.FromWire(parentId) is not { } id)
            return new((current.Revision, (parentId, [], [])));

        return new((current.Revision,
            (parentId, Properties(current.Layout, id, propertyNames), Children(current, id, recursionDepth, propertyNames))));
    }

    public ValueTask<(int, Dictionary<string, VariantValue>)[]> GetGroupPropertiesAsync(int[] ids, string[] propertyNames)
    {
        var current = Current();
        return new(ids
            .Select(wireId => (WireId: wireId, Id: current.FromWire(wireId)))
            .Where(x => x.Id is not null)
            .Select(x => (x.WireId, Properties(current.Layout, x.Id!.Value, propertyNames)))
            .ToArray());
    }

    public ValueTask<VariantValue> GetPropertyAsync(int id, string name)
    {
        var current = Current();
        if (current.FromWire(id) is { } layoutId
            && current.Layout.NodeAt(layoutId) is { } node
            && Describe(node).TryGetValue(name, out var value))
            return new(value);
        throw new DBusErrorReplyException("org.freedesktop.DBus.Error.InvalidArgs", $"No property '{name}' on menu item {id}.");
    }

    public ValueTask EventAsync(int id, string eventId, VariantValue data, uint timestamp)
    {
        OnEvent(id, eventId);
        return default;
    }

    public ValueTask<int[]> EventGroupAsync((int, string, VariantValue, uint)[] events)
    {
        foreach (var (id, eventId, _, _) in events)
            OnEvent(id, eventId);
        return new([]);
    }

    public ValueTask<bool> AboutToShowAsync(int id) => new(false);

    public ValueTask<(int[] UpdatesNeeded, int[] IdErrors)> AboutToShowGroupAsync(int[] ids) => new(([], []));

    private MenuGeneration Current()
    {
        lock (_gate)
            return _current;
    }

    // A click on an id from an earlier menu finds no handler: it never runs the item now at that position.
    private void OnEvent(int wireId, string eventId)
    {
        if (eventId != "clicked")
            return;
        var current = Current();
        if (current.FromWire(wireId) is { } id)
            current.Layout.HandlerAt(id)?.Invoke();
    }

    private static Dictionary<string, VariantValue> Properties(MenuLayout layout, int id, string[] names)
    {
        if (layout.NodeAt(id) is not { } node)
            return [];
        var all = Describe(node);
        return names.Length == 0 ? all : all.Where(p => names.Contains(p.Key)).ToDictionary();
    }

    private static VariantValue[] Children(MenuGeneration current, int id, int depth, string[] names)
    {
        var layout = current.Layout;
        var ids = layout.ChildrenOf(id);
        if (depth == 0 || ids.IsEmpty)
            return [];

        var childDepth = depth < 0 ? -1 : depth - 1;
        var children = new VariantValue[ids.Length];
        for (var i = 0; i < ids.Length; i++)
        {
            children[i] = VariantValue.Struct(
                VariantValue.Int32(current.ToWire(ids[i])),
                new Dict<string, VariantValue>(Properties(layout, ids[i], names)).AsVariantValue(),
                VariantValue.ArrayOfVariant(Children(current, ids[i], childDepth, names)));
        }

        return children;
    }

    private static Dictionary<string, VariantValue> Labeled(string label, bool enabled, string? iconName = null, int? toggleState = null)
    {
        Dictionary<string, VariantValue> props = new() { ["label"] = Escape(label) };
        if (!enabled)
            props["enabled"] = false;
        if (iconName is not null)
            props["icon-name"] = iconName;
        if (toggleState is { } state)
        {
            props["toggle-type"] = "checkmark";
            props["toggle-state"] = state;
        }

        return props;
    }

    // dbusmenu reads a single '_' as an access-key marker.
    private static string Escape(string label) => label.Replace("_", "__", StringComparison.Ordinal);
}
