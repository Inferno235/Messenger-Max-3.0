using Server.Networking;
using Server.Storage;
using System.IO;

Console.InputEncoding = Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args.Length == 0)
    Console.Write("TCP-порт [5050] > ");
string? input = args.FirstOrDefault() ?? Console.ReadLine();
if (!int.TryParse(string.IsNullOrWhiteSpace(input) ? "5050" : input, out int port)
    || port is < 1 or > 65535)
{
    Console.Error.WriteLine("Нужен порт от 1 до 65535.");
    return 1;
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};

try
{
    var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NetworkChat", "History", port.ToString());
    Console.WriteLine($"История — {path}");
    await new ChatServer(port, new FileHistory(path)).RunAsync(stop.Token);
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Ошибка сервера. {ex.Message}");
    return 1;
}
