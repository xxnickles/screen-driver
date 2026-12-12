using Tmds.DBus.Protocol;
using TrayKit.DBus;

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
    private const string WatcherPath = "/StatusNotifierWatcher";
    private const string NotificationsPath = "/org/freedesktop/Notifications";

    private readonly DBusConnection _connection;
    private readonly string _serviceName;
    private readonly string _appName;
    private readonly StatusNotifierItemHandler _item;
    private readonly MenuHandler _menu;
    private readonly Notifications _notifications;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _registration;
    private int _disposed;

    /// <summary>Exports the objects and starts registration; <paramref name="serviceName"/> must already be owned.</summary>
    private TrayIcon(DBusConnection connection, string serviceName, TrayIconOptions options)
    {
        _connection = connection;
        _serviceName = serviceName;
        _appName = options.Title;
        _item = new StatusNotifierItemHandler(connection, options.Id, options.Title, options.Icon, options.ToolTip);
        _menu = new MenuHandler(connection);
        _notifications = new Notifications(connection, Notifications.DBusInterfaceName, NotificationsPath);

        connection.AddMethodHandler(_item);
        connection.AddMethodHandler(_menu);
        _registration = KeepRegisteredAsync(_stopping.Token);
    }

    /// <summary>Raised per vertical wheel notch over the icon.</summary>
    public event Action<ScrollDirection>? Scrolled
    {
        add => _item.Scrolled += value;
        remove => _item.Scrolled -= value;
    }

    public event Action? MiddleClicked
    {
        add => _item.MiddleClicked += value;
        remove => _item.MiddleClicked -= value;
    }

    /// <summary>Shows the icon; returns once exported, registering with the tray host whenever one is (or later becomes) available.</summary>
    /// <exception cref="InvalidOperationException">No session bus address is set.</exception>
    public static async Task<TrayIcon> StartAsync(TrayIconOptions options, CancellationToken ct = default)
    {
        var address = DBusAddress.Session
            ?? throw new InvalidOperationException("No D-Bus session bus address (DBUS_SESSION_BUS_ADDRESS is not set).");
        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync().AsTask().WaitAsync(ct).ConfigureAwait(false);

            // The name must be owned before the objects are exported.
            var serviceName = $"org.kde.StatusNotifierItem-{Environment.ProcessId}-1";
            await connection.RequestNameAsync(serviceName, RequestNameOptions.Default).WaitAsync(ct).ConfigureAwait(false);

            return new TrayIcon(connection, serviceName, options);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public void SetIcon(TrayImage icon)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        _item.SetIcon(icon);
    }

    public void SetToolTip(TrayToolTip toolTip)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        _item.SetToolTip(toolTip);
    }

    /// <summary>Replaces the whole menu.</summary>
    public void SetMenu(IReadOnlyList<MenuEntry> menu)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        _menu.SetMenu(menu);
    }

    /// <summary>Shows a desktop notification; failures surface as exceptions.</summary>
    public Task NotifyAsync(string summary, string body, TrayImage? icon = null)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        var appIcon = icon switch
        {
            null => "",
            ThemeIcon theme => theme.Name,
            CustomIcon custom => new Uri(Path.GetFullPath(custom.SvgPath)).AbsoluteUri,
        };

        // replaces_id 0: reusing a previous id updates that popup silently instead of showing a new one.
        return _notifications.NotifyAsync(_appName, 0, appIcon, summary, body, [], [], -1);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        await _stopping.CancelAsync().ConfigureAwait(false);
        await _registration.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _connection.Dispose();
        _stopping.Dispose();
    }

    // kded6 owns the watcher; when it restarts, every item must register again.
    private async Task KeepRegisteredAsync(CancellationToken ct)
    {
        var watcher = new StatusNotifierWatcher(_connection, StatusNotifierWatcher.DBusInterfaceName, WatcherPath);
        using var owners = await _connection.WatchNameOwnerAsync(StatusNotifierWatcher.DBusInterfaceName).ConfigureAwait(false);

        while (!ct.IsCancellationRequested)
        {
            var owner = owners.GetCurrentOwner();
            if (owner is null)
            {
                await owners.WaitForOwnerAsync(ct).ConfigureAwait(false);
                continue;
            }

            try
            {
                await watcher.RegisterStatusNotifierItemAsync(_serviceName).ConfigureAwait(false);
            }
            catch (DBusErrorReplyException)
            {
                // The owner went away mid-call; its owner-changed token below fires and the loop retries.
            }

            using var ownerGone = CancellationTokenSource.CreateLinkedTokenSource(owners.GetOwnerChangedCancellationToken(owner), ct);
            await Task.Delay(Timeout.Infinite, ownerGone.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
