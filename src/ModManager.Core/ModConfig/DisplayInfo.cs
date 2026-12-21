using System.Text.Json;

namespace ModManager.Core.ModConfig;

/// <summary>How one setting is shown: its display name, group, description and order.</summary>
public sealed record SettingDisplay(string? Name, string? Category, string? Description, int Order, bool Browsable, bool Advanced, bool Developer = false);

/// <summary>
/// Reads the display file a mod ships for the manager: modmanager.json in the mod's folder
/// (or &lt;DllName&gt;.modmanager.json beside a loose DLL). Format:
/// { "format": 1, "plugins": { "&lt;guid&gt;": { "entries": [ { "section", "key", "name",
///   "category", "description", "order", "browsable", "advanced", "developer" } ] } } }
/// Every field except section and key is optional.
/// </summary>
public static class DisplayInfo
{
    public const string FileName = "modmanager.json";
    public const string LooseSuffix = ".modmanager.json";

    /// <summary>Display info by (section, key) for one plugin of a mod. Empty when the mod ships none.</summary>
    public static IReadOnlyDictionary<(string Section, string Key), SettingDisplay> For(string modPath, bool isFolder, string guid)
    {
        foreach (string file in Candidates(modPath, isFolder))
        {
            var found = Read(file, guid);
            if (found.Count > 0)
                return found;
        }
        return new Dictionary<(string, string), SettingDisplay>();
    }

    private static IEnumerable<string> Candidates(string modPath, bool isFolder)
    {
        if (!isFolder)
        {
            string loose = Path.Combine(Path.GetDirectoryName(modPath) ?? "", Path.GetFileNameWithoutExtension(modPath) + LooseSuffix);
            return File.Exists(loose) ? [loose] : [];
        }
        if (!Directory.Exists(modPath))
            return [];
        try
        {
            return Directory.EnumerateFiles(modPath, "*modmanager.json", SearchOption.AllDirectories)
                .Where(f => Path.GetFileName(f).Equals(FileName, StringComparison.OrdinalIgnoreCase)
                         || f.EndsWith(LooseSuffix, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Count(c => c == Path.DirectorySeparatorChar))
                .Take(8)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Entries for one plugin in one display file. Empty when the file is missing, damaged or lacks the plugin.</summary>
    public static IReadOnlyDictionary<(string Section, string Key), SettingDisplay> Read(string path, string guid)
    {
        var result = new Dictionary<(string, string), SettingDisplay>();
        if (!File.Exists(path))
            return result;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("plugins", out JsonElement plugins) || plugins.ValueKind != JsonValueKind.Object)
                return result;
            JsonElement plugin = default;
            bool hasPlugin = false;
            foreach (JsonProperty p in plugins.EnumerateObject())
                if (p.Name.Equals(guid, StringComparison.OrdinalIgnoreCase)) { plugin = p.Value; hasPlugin = true; break; }
            if (!hasPlugin || plugin.ValueKind != JsonValueKind.Object ||
                !plugin.TryGetProperty("entries", out JsonElement entries) || entries.ValueKind != JsonValueKind.Array)
                return result;
            foreach (JsonElement e in entries.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object)
                    continue;
                string? section = Str(e, "section"), key = Str(e, "key");
                if (section == null || key == null)
                    continue;
                result[(section, key)] = new SettingDisplay(
                    Str(e, "name"), Str(e, "category"), Str(e, "description"),
                    e.TryGetProperty("order", out JsonElement o) && o.ValueKind == JsonValueKind.Number && o.TryGetInt32(out int order) ? order : 0,
                    !e.TryGetProperty("browsable", out JsonElement b) || b.ValueKind != JsonValueKind.False,
                    e.TryGetProperty("advanced", out JsonElement a) && a.ValueKind == JsonValueKind.True,
                    e.TryGetProperty("developer", out JsonElement d) && d.ValueKind == JsonValueKind.True);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
        return result;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
}
