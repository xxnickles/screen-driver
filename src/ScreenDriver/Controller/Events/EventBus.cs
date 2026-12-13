using System.Threading.Channels;

namespace ScreenDriver.Controller.Events;

public sealed class EventBus
{
    private readonly Channel<Event> _channel = Channel.CreateUnbounded<Event>();

    public void Publish(Event e) => _channel.Writer.TryWrite(e);

    /// <summary>Readers finish once queued events are drained; later publishes are dropped.</summary>
    public void Complete() => _channel.Writer.TryComplete();

    public IAsyncEnumerable<Event> ReadAllAsync(CancellationToken ct) =>
        _channel.Reader.ReadAllAsync(ct);
}
