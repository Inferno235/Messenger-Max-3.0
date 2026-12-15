using System.Buffers.Binary;
using System.IO;
using System.Net.Sockets;
using System.Text.Json;

namespace Shared;


public sealed class Connection(TcpClient socket) : IDisposable
{
    private readonly SemaphoreSlim _writer = new(1);
    private const int MaxPacket = 8 * 1024 * 1024; 

    public async Task SendAsync(Packet packet, CancellationToken token = default)
    {
        await _writer.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var data = JsonSerializer.SerializeToUtf8Bytes(packet);
            if (data.Length > MaxPacket)
                throw new InvalidDataException("Пакет слишком большой.");

            var header = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(header, data.Length);
            var stream = socket.GetStream();
            await stream.WriteAsync(header, token).ConfigureAwait(false);
            await stream.WriteAsync(data, token).ConfigureAwait(false);
        }
        finally
        {
            _writer.Release();
        }
    }

    public async Task<Packet> ReceiveAsync(CancellationToken token = default)
    {
        var stream = socket.GetStream();
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int size = BinaryPrimitives.ReadInt32BigEndian(header);
        if (size is <= 0 or > MaxPacket)
            throw new InvalidDataException("Некорректная длина пакета.");

        var data = new byte[size];
        await stream.ReadExactlyAsync(data, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<Packet>(data)
            ?? throw new InvalidDataException("Пустой пакет.");
    }

    public void Dispose() => socket.Dispose();
}