using System.Text.Json;

namespace ModManager.Core.Updates;

/// <summary>Release notes of updates the manager installed, shown as "What's new" for a while afterwards.</summary>
public sealed class NotesHistory(string file)
{
    public static readonly TimeSpan ShowFor = TimeSpan.FromDays(14);

    private sealed record Entry(string Version, string Notes, DateTime UpdatedUtc);

    private Dictionary<string, Entry> Load()
    {
        try
        {
            return File.Exists(file)
                ? JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(file)) ?? []
                : [];
        }
        catch (Exception e) when (e is IOException or JsonException) { return []; }
    }

    public void Record(string guid, Version version, string? notes, DateTime? nowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(notes))
            return;
        Dictionary<string, Entry> all = Load();
        all[guid] = new Entry(VersionText.Display(version), notes, nowUtc ?? DateTime.UtcNow);
        try { File.WriteAllText(file, JsonSerializer.Serialize(all)); }
        catch (IOException) { }
    }

    /// <summary>The notes for the installed version, if the manager installed it within <see cref="ShowFor"/>.</summary>
    public string? Recent(string guid, string installedVersion, DateTime? nowUtc = null)
    {
        if (!Load().TryGetValue(guid, out Entry? entry) || (nowUtc ?? DateTime.UtcNow) - entry.UpdatedUtc > ShowFor)
            return null;
        return VersionText.TryParse(installedVersion, out Version installed) && VersionText.Display(installed) == entry.Version
            ? entry.Notes : null;
    }
}
