using System.IO;
using System.Net;
using System.Net.Sockets;
using Shared;

namespace Client.Services;

public sealed class ChatSession : IDisposable
{
    private readonly TcpClient _socket = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Connection _connection;
    public Guid Id { get; private set; }

    public ChatSession() => _connection = new Connection(_socket);

    public async Task RunAsync(IPAddress address, int port, string name, Func<Packet, Task> display)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        await _socket.ConnectAsync(address, port, timeout.Token);
        await _connection.SendAsync(new(Kind.Login, name), timeout.Token);
        var welcome = await _connection.ReceiveAsync(timeout.Token);
        if (welcome.Kind != Kind.Welcome)
            throw new InvalidDataException(welcome.Text);
        Id = welcome.Session;
        await display(welcome);

        while (!_stop.IsCancellationRequested)
            await display(await _connection.ReceiveAsync(_stop.Token));
    }

    public Task SendAsync(Packet request) =>
        Task.Run(() => _connection.SendAsync(request, _stop.Token));

    public void Dispose()
    {
        _stop.Cancel();
        _connection.Dispose();
    }
}
