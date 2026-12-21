namespace MemoApp.Memos;

/// <summary>
/// A named board that owns memos. Stored in the memo container (partition key: userId);
/// board ids carry <see cref="IdPrefix"/> so they never collide with memo ids or get treated as memos.
/// </summary>
public class Board
{
    public const string IdPrefix = "board-";
    public const string DefaultId = IdPrefix + "default";
    public const string DefaultName = "My board";
    public const int MaxNameLength = 60;

    public string? Id { get; set; }
    public string? UserId { get; set; }
    public string? Name { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public static bool IsBoardId(string? id) => id?.StartsWith(IdPrefix, StringComparison.Ordinal) == true;

    /// <summary>Returns the trimmed name, or null when it is empty or too long.</summary>
    public static string? NormalizeName(string? name)
    {
        var trimmed = name?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxNameLength ? null : trimmed;
    }
}

public record BoardRequest(string? Name);
