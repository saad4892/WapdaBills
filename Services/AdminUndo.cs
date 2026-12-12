using System.Text.Json;

namespace WapdaBill.Services;

/// <summary>One stored value captured before a save. Value is null when the
/// row did not exist before the save (undo then deletes the row).</summary>
public sealed record UndoEntry(string Group, string Key, string? Value);

/// <summary>
/// One level of undo for admin saves (Saad 2026-12-12, issue 9). Before a
/// Pages / Site content / FAQ save writes anything, the previous values are
/// snapshotted into ContentSettings (group "adminundo", key = scope). The
/// "Undo last save" button restores them and clears the snapshot, so undo
/// covers exactly the last save in that scope — it is not a history.
/// </summary>
public sealed record UndoSnapshot(string Label, DateTime SavedAtUtc, IReadOnlyList<UndoEntry> Entries)
{
    public string ToJson() => JsonSerializer.Serialize(new
    {
        Label,
        SavedAtUtc,
        Entries = Entries.Select(e => new { e.Group, e.Key, e.Value }).ToArray(),
    });

    public static UndoSnapshot? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var label = root.TryGetProperty("Label", out var l) ? l.GetString() ?? "" : "";
            var savedAt = root.TryGetProperty("SavedAtUtc", out var s) && s.TryGetDateTime(out var dt)
                ? dt
                : DateTime.MinValue;
            var entries = new List<UndoEntry>();
            if (root.TryGetProperty("Entries", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    var group = item.TryGetProperty("Group", out var g) ? g.GetString() : null;
                    var key = item.TryGetProperty("Key", out var k) ? k.GetString() : null;
                    var value = item.TryGetProperty("Value", out var v) && v.ValueKind == JsonValueKind.String
                        ? v.GetString()
                        : null;
                    if (!string.IsNullOrEmpty(group) && !string.IsNullOrEmpty(key))
                    {
                        entries.Add(new UndoEntry(group, key, value));
                    }
                }
            }

            return entries.Count == 0 ? null : new UndoSnapshot(label, savedAt, entries);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public static class AdminUndo
{
    public const string Group = "adminundo";

    public static string PageScope(string kind, string id) => $"pages:{kind}:{id}";

    public static string ContentScope(string group) => $"content:{group}";

    public static string FaqScope(string pageUrl) =>
        $"pagefaqs:{ContentSettingsService.NormalizePageUrl(pageUrl)}";
}
