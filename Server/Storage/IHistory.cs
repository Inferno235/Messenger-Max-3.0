using Shared;

namespace Server.Storage;

public interface IHistory
{
    IEnumerable<ChatMessage> Load();
    void Save(ChatMessage message);
    void Delete(long id);
}