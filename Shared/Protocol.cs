using System.Text.Json.Serialization;

namespace Shared;

[JsonConverter(typeof(JsonStringEnumConverter<Kind>))]
public enum Kind
{
    Login, Welcome, Users, Notice, Error, Post, Edit, Delete, Ready
}

public record ChatMessage(
    long Id, Guid Session, string Author, DateTimeOffset SentAt,
    string Text, byte[]? Image = null, bool Edited = false);

public record Packet(
    Kind Kind,
    string Text = "",
    long Id = 0,
    byte[]? Image = null,
    Guid Session = default,
    string[]? Names = null,
    ChatMessage? Message = null,
    DateTimeOffset? Time = null);

public static class Limits
{
    public const int Name = 24;
    public const int Text = 4000;
    public const int Image = 5 * 1024 * 1024;

    public static bool IsPng(byte[] bytes) =>
        bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });

    public static bool IsSupported(byte[] bytes) =>
        bytes.Length <= Image && (IsPng(bytes) ||
        bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 }));
}