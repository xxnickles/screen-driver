using System.Reflection;
using System.Runtime.InteropServices;
using ScreenDriver;
using ScreenDriver.Controller;
using ScreenDriver.Controller.Events;
using ScreenDriver.Device;
using ScreenDriver.Themes;
using ScreenDriver.Tray;
using TrayKit;

var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
    ?? "unknown";
if (args is ["--version"])
{
    Console.WriteLine($"ScreenDriver {version}");
    return;
}

// Per-user runtime dir (mode 0700): in a shared /tmp another user could pre-create the file and block startup.
var lockDir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtimeDir
    ? runtimeDir
    : Path.GetTempPath();
var lockPath = Path.Combine(lockDir, "screendriver.lock");
FileStream lockFile;
try
{
    lockFile = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
}
catch (IOException)
{
    Console.Error.WriteLine("ScreenDriver is already running.");
    return;
}
catch (UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Cannot open the lock file {lockPath}.");
    return;
}

await using var resource = lockFile;

var port = args.Length > 0 ? args[0] : null;

var registry = new ThemeRegistry(
    new Dictionary<string, (ScreenLayoutMode, Func<Theme>)>
    {
        ["band-maid"] = (ScreenLayoutMode.Landscape, () => new BandMaidTheme()),
        ["static"] = (ScreenLayoutMode.Landscape, () => new StaticTheme()),
        ["eva"] = (ScreenLayoutMode.Portrait, () => new EvaTheme()),
    },
    new Dictionary<ScreenLayoutMode, string>
    {
        [ScreenLayoutMode.Landscape] = "band-maid",
        [ScreenLayoutMode.Portrait] = "eva",
    });

var bus = new EventBus();
var log = ConsoleLog.RunAsync(bus);
bus.Publish(new Info("Program", $"ScreenDriver {version} starting."));

using var shutdown = new CancellationTokenSource();
void OnSignal(PosixSignalContext context)
{
    context.Cancel = true;
    shutdown.Cancel();
}
// SIGHUP: a closed terminal must still turn the screen off.
using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, OnSignal);
using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSignal);
using var sighup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, OnSignal);

var settingsStore = new SettingsStore(SettingsStore.DefaultPath(), bus);
await using var controller = new ScreenController(registry, bus, settingsStore.Load(registry), port);
controller.StateChanged += state => settingsStore.Save(state.Settings);

TrayIcon? tray = null;
TrayPresenter? presenter = null;
try
{
    tray = await TrayIcon.StartAsync(TrayContent.OptionsFor(controller.State), shutdown.Token);
    presenter = new TrayPresenter(tray, controller, registry, bus, TimeProvider.System);
}
catch (Exception ex)
{
    bus.Publish(new Error("Program", ex));
    if (tray is not null)
        await tray.DisposeAsync();
    tray = null;
}

controller.Start(shutdown.Token);
bus.Publish(new Info("Program", tray is null
    ? "Running without a tray icon; Ctrl+C to quit."
    : "Running in the tray; Quit from its menu or Ctrl+C."));

var signalled = Task.Delay(Timeout.Infinite, shutdown.Token);
Task[] stopWhen = presenter is null ? [signalled] : [signalled, presenter.QuitRequested];
await Task.WhenAny(stopWhen);

bus.Publish(new Info("Program", "Shutting down."));
if (presenter is not null)
    await presenter.DisposeAsync();
if (tray is not null)
    await tray.DisposeAsync();
await controller.Stop();

bus.Complete();
await log;