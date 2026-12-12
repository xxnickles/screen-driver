using Tmds.DBus.Protocol;
using TrayKit.DBus;

namespace TrayKit;

/// <summary>Serves <c>org.kde.StatusNotifierItem</c>; setters signal the host only when the value changed.</summary>
internal sealed class StatusNotifierItemHandler(DBusConnection connection, string id, string title, TrayImage icon, TrayToolTip toolTip)
    : DBusHandler(connection, ItemPath, handlesChildPaths: false, handleOnCapturedContext: false),
      IStatusNotifierItemHandler, IStatusNotifierItemProperties
{
    public const string ItemPath = "/StatusNotifierItem";

    private readonly Lock _gate = new();
    private TrayImage _icon = icon;
    private TrayToolTip _toolTip = toolTip;

    public event Action<ScrollDirection>? Scrolled;

    public event Action? MiddleClicked;

    public void SetIcon(TrayImage newIcon)
    {
        lock (_gate)
        {
            if (_icon == newIcon)
                return;
            _icon = newIcon;
        }

        Connection.EmitNewIcon(Path);
    }

    public void SetToolTip(TrayToolTip newToolTip)
    {
        lock (_gate)
        {
            if (_toolTip == newToolTip)
                return;
            _toolTip = newToolTip;
        }

        Connection.EmitNewToolTip(Path);
    }

    public ValueTask HandleGetPropertyAsync(IStatusNotifierItemHandler.GetPropertyContext context)
    {
        lock (_gate)
            return context.Handle(this);
    }

    public ValueTask HandleGetAllPropertiesAsync(IStatusNotifierItemHandler.GetAllPropertiesContext context)
    {
        lock (_gate)
            return context.Handle(this);
    }

    public ValueTask ContextMenuAsync(int x, int y) => default;

    public ValueTask ActivateAsync(int x, int y) => default;

    public ValueTask SecondaryActivateAsync(int x, int y)
    {
        MiddleClicked?.Invoke();
        return default;
    }

    public ValueTask ScrollAsync(int delta, string orientation)
    {
        if (delta != 0 && orientation.Equals("vertical", StringComparison.OrdinalIgnoreCase))
            Scrolled?.Invoke(delta > 0 ? ScrollDirection.Up : ScrollDirection.Down);
        return default;
    }

    string IStatusNotifierItemProperties.Category => "Hardware";
    string IStatusNotifierItemProperties.Id => id;
    string IStatusNotifierItemProperties.Title => title;

    // Passive moves the item into the tray's hidden overflow.
    string IStatusNotifierItemProperties.Status => "Active";

    int IStatusNotifierItemProperties.WindowId => 0;
    ObjectPath IStatusNotifierItemProperties.Menu => MenuHandler.MenuPath;
    bool IStatusNotifierItemProperties.ItemIsMenu => false;

    string IStatusNotifierItemProperties.IconThemePath => _icon switch
    {
        ThemeIcon => "",
        CustomIcon custom => System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(custom.SvgPath)) ?? "",
    };

    string IStatusNotifierItemProperties.IconName => _icon switch
    {
        ThemeIcon theme => theme.Name,
        CustomIcon custom => System.IO.Path.GetFileNameWithoutExtension(custom.SvgPath),
    };

    (int, int, byte[])[] IStatusNotifierItemProperties.IconPixmap => [];
    string IStatusNotifierItemProperties.OverlayIconName => "";
    (int, int, byte[])[] IStatusNotifierItemProperties.OverlayIconPixmap => [];
    string IStatusNotifierItemProperties.AttentionIconName => "";
    (int, int, byte[])[] IStatusNotifierItemProperties.AttentionIconPixmap => [];
    string IStatusNotifierItemProperties.AttentionMovieName => "";

    (string, (int, int, byte[])[], string, string) IStatusNotifierItemProperties.ToolTip =>
        ("", [], _toolTip.Title, string.Join('\n', _toolTip.Lines));
}
