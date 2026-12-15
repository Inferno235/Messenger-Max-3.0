using System.Threading.Channels;
using Shared;

namespace Server.Networking;

internal sealed class Participant(string name, Connection connection)
{
    private readonly Channel<Packet> _queue = Channel.CreateBounded<Packet>(256);
    public string Name { get; } = name;
    public Guid Session { get; } = Guid.NewGuid();

    public void Enqueue(Packet packet)
    {
        if (!_queue.Writer.TryWrite(packet))
            connection.Dispose();
    }

    public async Task SendLoopAsync(ChatMessage[] history, CancellationToken token)
    {
        try
        {
            await SendAsync(new(Kind.Welcome, Session: Session), token);
            foreach (var item in history)
                await SendAsync(new(Kind.Post, Message: item), token);
            await SendAsync(new(Kind.Ready), token);

            await foreach (var packet in _queue.Reader.ReadAllAsync(token))
                await SendAsync(packet, token);
        }
        finally
        {
            connection.Dispose();
        }
    }

    private async Task SendAsync(Packet packet, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        await connection.SendAsync(packet, timeout.Token);
    }
}
