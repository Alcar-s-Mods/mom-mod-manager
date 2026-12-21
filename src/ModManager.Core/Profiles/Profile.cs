using System.Text.Json;
using System.Text.Json.Serialization;
using ModManager.Core.Install;
using ModManager.Core.Mods;

namespace ModManager.Core.Profiles;

/// <summary>One mod in a profile: who it is, whether it is on, and where to get it.</summary>
public sealed record ProfileMod(string Key, string Name, string Version, bool Enabled, string? UpdateUrl = null, string? NexusUrl = null);

/// <summary>
/// A named set of mods and which of them are on. Saved and shared as a small JSON file;
/// it can carry the mods' settings files too.
/// </summary>
public sealed class Profile
{
    public const int CurrentFormat = 1;

    public int Format { get; set; } = CurrentFormat;
    public string Name { get; set; } = "";
    public DateTime SavedUtc { get; set; }
    public List<ProfileMod> Mods { get; set; } = [];

    /// <summary>Settings file name (e.g. com.alcar.mom.schedulefix.cfg) to its text. Empty unless included.</summary>
    public Dictionary<string, string> ConfigFiles { get; set; } = [];

    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>A unit's identity in a profile: its main plugin GUID, or its file name when it has none.</summary>
    public static string KeyOf(ModUnit unit) => unit.Main?.Guid ?? "file:" + unit.EntryName;

    public static Profile Capture(string name, IEnumerable<ModUnit> units, string? configFolder = null)
    {
        var profile = new Profile { Name = name, SavedUtc = DateTime.UtcNow };
        foreach (ModUnit unit in units.Where(u => u.State != ModState.DevScript))
        {
            profile.Mods.Add(new ProfileMod(KeyOf(unit), unit.Name, unit.Version, unit.State == ModState.Enabled,
                unit.Main?.UpdateUrl, unit.Main?.NexusUrl));
            if (configFolder == null)
                continue;
            foreach (PluginInfo plugin in unit.Plugins)
            {
                string cfg = Path.Combine(configFolder, plugin.Guid + ".cfg");
                if (File.Exists(cfg))
                    profile.ConfigFiles[plugin.Guid + ".cfg"] = File.ReadAllText(cfg);
            }
        }
        return profile;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static Profile FromJson(string json)
    {
        Profile? p;
        try { p = JsonSerializer.Deserialize<Profile>(json, Json); }
        catch (JsonException e) { throw new InstallException($"That file isn't a mod profile: {e.Message}"); }
        if (p == null || p.Mods == null || string.IsNullOrWhiteSpace(p.Name))
            throw new InstallException("That file isn't a mod profile.");
        if (p.Format > CurrentFormat)
            throw new InstallException("That profile was made by a newer version of the manager. Update the manager first.");
        // Accepts only plain .cfg file names.
        p.ConfigFiles = (p.ConfigFiles ?? []).Where(kv => IsPlainCfgName(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
        return p;
    }

    internal static bool IsPlainCfgName(string name) =>
        name.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) && name == Path.GetFileName(name) &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.StartsWith('.');
}

/// <summary>What applying a profile changed, and which of its mods aren't installed.</summary>
public sealed record ProfileApplyResult(IReadOnlyList<string> Enabled, IReadOnlyList<string> Disabled,
    IReadOnlyList<ProfileMod> Missing, IReadOnlyList<string> SettingsWritten);
