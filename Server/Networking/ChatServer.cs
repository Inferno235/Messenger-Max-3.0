using Server.Storage;
using Shared;
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace Server.Networking;

public sealed class ChatServer(int port, IHistory history)
{
    private readonly TcpListener _listener = new(IPAddress.Any, port);
    private readonly ChatRoom _room = new(history);
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public async Task RunAsync(CancellationToken token)
    {
        _listener.Start();
        Console.WriteLine($"Сервер слушает порт {Port}. Ctrl+C для остановки.");
        var clients = new List<Task>();
        try
        {
            while (!token.IsCancellationRequested)
            {
                var socket = await _listener.AcceptTcpClientAsync(token);
                clients.RemoveAll(task => task.IsCompleted);
                clients.Add(Task.Run(() => ServeAsync(socket, token)));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            _listener.Stop();
            await Task.WhenAll(clients);
        }
    }

    private async Task ServeAsync(TcpClient socket, CancellationToken token)
    {
        using var connection = new Connection(socket);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        Participant? user = null;
        Task sender = Task.CompletedTask;
        try
        {
            using var loginTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            loginTimeout.CancelAfter(TimeSpan.FromSeconds(15));
            var login = await connection.ReceiveAsync(loginTimeout.Token);
            var name = login.Text?.Trim() ?? "";
            if (login.Kind != Kind.Login || name.Length is 0 or > Limits.Name || name.Any(char.IsControl))
            {
                await connection.SendAsync(new(Kind.Error, "Введите имя от 1 до 24 символов."), token);
                return;
            }

            user = new Participant(name, connection);
            var history = _room.Join(user);
            if (history == null)
            {
                await connection.SendAsync(new(Kind.Error, "Это имя уже занято."), token);
                return;
            }

            sender = user.SendLoopAsync(history, lifetime.Token);
            while (!token.IsCancellationRequested)
                _room.Handle(user, await connection.ReceiveAsync(token));
        }
        catch (Exception ex) when (ex is EndOfStreamException or OperationCanceledException) { }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Соединение закрыто. {ex.Message}");
        }
        finally
        {
            if (user != null)
                _room.Leave(user);
            lifetime.Cancel();
            try { await sender; }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); }
        }
    }
}
