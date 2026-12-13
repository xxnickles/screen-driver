using System.Globalization;
using ScreenDriver.Controller.Events;

namespace ScreenDriver;

/// <summary>Writes bus events to stdout until <see cref="EventBus.Complete"/> drains the bus.</summary>
public static class ConsoleLog
{
    public static Task RunAsync(EventBus bus) => Task.Run(async () =>
    {
        await foreach (var e in bus.ReadAllAsync(CancellationToken.None))
            Write(Format(e, DateTime.Now));
    });

    private static string Format(Event e, DateTime time)
    {
        var level = e switch
        {
            Error => "ERR",
            Warning => "WRN",
            Info => "INF",
        };
        var message = e is Error error ? $"{error.Exception.GetType().Name}: {e.Message}" : e.Message;
        var timestamp = time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        return $"{timestamp} [{level}] [{e.Source}] {message}";
    }

    // stdout may be gone (terminal closed, SIGHUP); logging must not break shutdown.
    private static void Write(string line)
    {
        try
        {
            Console.Out.WriteLine(line);
        }
        catch (IOException)
        {
        }
    }
}
