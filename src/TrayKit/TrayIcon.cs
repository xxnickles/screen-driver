namespace TrayKit;

public enum ScrollDirection { Up, Down }

/// <summary>Equal when the title and every line match.</summary>
public sealed record TrayToolTip(string Title, IReadOnlyList<string> Lines)
{
    public bool Equals(TrayToolTip? other) =>
        other is not null && Title == other.Title && Lines.SequenceEqual(other.Lines);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Title);
        foreach (var line in Lines)
            hash.Add(line);
        return hash.ToHashCode();
    }
}

/// <param name="Id">Stable across runs: Plasma stores the item's shown/hidden setting per Id.</param>
public sealed record TrayIconOptions(string Id, string Title, TrayImage Icon, TrayToolTip ToolTip);

/// <summary>A KDE tray icon (StatusNotifierItem) with a dbusmenu menu; events and menu clicks fire on the D-Bus dispatch thread.</summary>
public sealed class TrayIcon : IAsyncDisposable
{
    private TrayIcon()
    {
    }

    /// <summary>Raised per vertical wheel notch over the icon.</summary>
    public event Action<ScrollDirection>? Scrolled;

    public event Action? MiddleClicked;

    public static Task<TrayIcon> StartAsync(TrayIconOptions options, CancellationToken ct = default) =>
        throw new NotImplementedException();

    public void SetIcon(TrayImage icon) => throw new NotImplementedException();

    public void SetToolTip(TrayToolTip toolTip) => throw new NotImplementedException();

    /// <summary>Replaces the whole menu.</summary>
    public void SetMenu(IReadOnlyList<MenuEntry> menu) => throw new NotImplementedException();

    public Task NotifyAsync(string summary, string body, TrayImage? icon = null) =>
        throw new NotImplementedException();

    public ValueTask DisposeAsync() => throw new NotImplementedException();
}
