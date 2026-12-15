using Server.Networking;
using Server.Storage;
using Shared;
using System.IO;

namespace Server;

internal sealed class ChatRoom
{
    private readonly IHistory _storage;
    private readonly SortedDictionary<long, ChatMessage> _messages = new();
    private readonly List<Participant> _people = new();
    private readonly object _gate = new();
    private long _lastId;

    public ChatRoom(IHistory storage)
    {
        _storage = storage;
        foreach (var item in storage.Load())
        {
            _messages.Add(item.Id, item);
            _lastId = Math.Max(_lastId, item.Id);
        }
    }

    public ChatMessage[]? Join(Participant user)
    {
        lock (_gate)
        {
            if (_people.Any(p => p.Name.Equals(user.Name, StringComparison.OrdinalIgnoreCase)))
                return null;

            _people.Add(user);
            Announce($"{user.Name} входит в чат");
            return _messages.Values.ToArray();
        }
    }

    public void Leave(Participant user)
    {
        lock (_gate)
        {
            if (_people.Remove(user))
                Announce($"{user.Name} покидает чат");
        }
    }

    private void Announce(string text)
    {
        Broadcast(new(Kind.Notice, text, Time: DateTimeOffset.UtcNow));
        Broadcast(new(Kind.Users, Names: _people.Select(p => p.Name).Order().ToArray()));
        Console.WriteLine(text);
    }

    private void Broadcast(Packet packet)
    {
        foreach (var person in _people)
            person.Enqueue(packet);
    }

    public void Handle(Participant user, Packet request)
    {
        var received = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            try
            {
                Apply(user, request, received);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(ex.Message);
                user.Enqueue(new(Kind.Error, "Не удалось сохранить изменение на сервере."));
            }
        }
    }

    private void Apply(Participant user, Packet request, DateTimeOffset received)
    {
        string text = request.Text?.Trim() ?? "";
        if (text.Length > Limits.Text ||
            (request.Image != null && !Limits.IsSupported(request.Image)))
        {
            user.Enqueue(new(Kind.Error, "Допустимо до 4000 символов и PNG/JPEG до 5 МБ."));
            return;
        }

        if (request.Kind == Kind.Post && (text.Length > 0 || request.Image != null))
        {
            Save(new(++_lastId, user.Session, user.Name, received, text, request.Image), Kind.Post);
            return;
        }

        if (!_messages.TryGetValue(request.Id, out var item) || item.Session != user.Session)
        {
            user.Enqueue(new(Kind.Error, "Можно менять только свои сообщения текущего сеанса."));
            return;
        }

        switch (request.Kind)
        {
            case Kind.Edit when text.Length > 0 || item.Image != null || request.Image != null:
                Save(item with { Text = text, Image = request.Image ?? item.Image, Edited = true }, Kind.Edit);
                break;
            case Kind.Delete:
                _storage.Delete(item.Id);
                _messages.Remove(item.Id);
                Broadcast(new(Kind.Delete, Id: item.Id));
                break;
            default:
                user.Enqueue(new(Kind.Error, "Пустое сообщение или неизвестная команда."));
                break;
        }
    }

    private void Save(ChatMessage item, Kind kind)
    {
        _storage.Save(item);
        _messages[item.Id] = item;
        Broadcast(new(kind, Message: item));
    }
}
