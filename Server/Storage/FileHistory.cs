using Shared;
using System.IO;
using System.Text.Json;

namespace Server.Storage;

// Отдельный файл на сообщение позволяет менять текст без перезаписи всех изображений.
public sealed class FileHistory(string directory) : IHistory
{
    private string FileName(long id) => Path.Combine(directory, $"{id:D20}.json");

    public IEnumerable<ChatMessage> Load()
    {
        Directory.CreateDirectory(directory);
        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Order())
        {
            using var file = File.OpenRead(path);
            yield return JsonSerializer.Deserialize<ChatMessage>(file)
                ?? throw new InvalidDataException($"Не удалось прочитать {path}");
        }
    }

    public void Save(ChatMessage message)
    {
        string path = FileName(message.Id);
        using (var file = File.Create(path + ".tmp"))
            JsonSerializer.Serialize(file, message);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    public void Delete(long id) => File.Delete(FileName(id));
}
