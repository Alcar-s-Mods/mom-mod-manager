namespace ModManager.Core;

/// <summary>Describes how a list changed between two reads, such as "2 new saves, 1 removed".</summary>
public static class ChangeSummary
{
    public static string Describe(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after,
                                  string singular, string plural)
    {
        int added = after.Keys.Count(k => !before.ContainsKey(k));
        int removed = before.Keys.Count(k => !after.ContainsKey(k));
        int changed = after.Count(p => before.TryGetValue(p.Key, out string? old) && old != p.Value);
        if (added + removed + changed == 0)
            return "No changes";
        var parts = new List<string>();
        if (added > 0) parts.Add($"{added} new {(added == 1 ? singular : plural)}");
        if (changed > 0) parts.Add(parts.Count == 0 ? $"{changed} {(changed == 1 ? singular : plural)} changed" : $"{changed} changed");
        if (removed > 0) parts.Add(parts.Count == 0 ? $"{removed} {(removed == 1 ? singular : plural)} removed" : $"{removed} removed");
        return string.Join(", ", parts);
    }
}
