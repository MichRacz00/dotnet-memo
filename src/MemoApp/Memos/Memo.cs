using System.Text.Json;
using System.Text.Json.Serialization;

namespace MemoApp.Memos;

[JsonConverter(typeof(MemoTypeConverter))]
public enum MemoType
{
    StickyNote,
    BigSheet
}

/// <summary>Reads type names case-insensitively (trimmed) and writes "StickyNote"/"BigSheet".</summary>
public class MemoTypeConverter : JsonConverter<MemoType>
{
    public override MemoType Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var name = reader.GetString()?.Trim();
        foreach (var value in Enum.GetValues<MemoType>())
        {
            if (string.Equals(value.ToString(), name, StringComparison.OrdinalIgnoreCase)) return value;
        }

        var allowed = string.Join(", ", Enum.GetValues<MemoType>().Select(v => v.ToString().ToLowerInvariant()));
        throw new JsonException($"Unknown type: {name}. Allowed: [{allowed}]");
    }

    public override void Write(Utf8JsonWriter writer, MemoType value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

public class Memo
{
    public string? Id { get; set; }
    public string? UserId { get; set; }
    /// <summary>Owning board; null only for memos created before boards existed (migrated lazily).</summary>
    public string? BoardId { get; set; }
    public string? Title { get; set; }
    public string? Content { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public MemoType? Type { get; set; }
}
