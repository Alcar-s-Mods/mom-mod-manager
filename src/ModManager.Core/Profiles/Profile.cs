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
                if (plugin.ConfigFileName is not { } cfgName)
                    continue;
                string cfg = Path.Combine(configFolder, cfgName);
                if (File.Exists(cfg))
                    profile.ConfigFiles[cfgName] = File.ReadAllText(cfg);
            }
        }
        return profile;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>The largest profile file the manager reads (5 MB).</summary>
    public const long MaxFileBytes = 5 * 1024 * 1024;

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
        p.Name = OneLine(p.Name, 60);
        p.Mods = p.Mods.Where(m => !string.IsNullOrWhiteSpace(m?.Key))
            .Select(m => m with { Key = OneLine(m.Key, 200), Name = OneLine(m.Name ?? m.Key, 60), Version = OneLine(m.Version ?? "", 20) })
            .ToList();
        return p;
    }

    /// <summary>
    /// Shared text shown in dialogs, as one line: invisible formatting characters and bullet symbols removed, at most 2 combining marks per character,
    /// every run of spaces, line breaks and control characters turned into one space, capped at <paramref name="max"/> characters as people see them,
    /// with at most 8 code points in each of those characters and at most 8 UTF-16 units per character overall.
    /// </summary>
    public static string OneLine(string text, int max)
    {
        int limit = max * MaxUnitsPerChar;
        var clean = new System.Text.StringBuilder(Math.Min(text.Length, limit));
        bool gap = false;
        int marks = 0;
        bool cut = false;
        foreach (System.Text.Rune rune in text.EnumerateRunes())
        {
            System.Globalization.UnicodeCategory category = System.Text.Rune.GetUnicodeCategory(rune);
            if (category == System.Globalization.UnicodeCategory.Format || Bullets.Contains(rune.Value))
                continue;
            bool mark = category is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.EnclosingMark
                or System.Globalization.UnicodeCategory.SpacingCombiningMark;
            if (mark && (clean.Length == 0 || gap || ++marks > MaxMarks))
                continue;
            if (!mark)
                marks = 0;
            if (System.Text.Rune.IsWhiteSpace(rune) || System.Text.Rune.IsControl(rune) ||
                category is System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator)
            {
                gap = clean.Length > 0;
                continue;
            }
            if (clean.Length + rune.Utf16SequenceLength + 1 > limit)
            {
                cut = true;
                break;
            }
            if (gap)
                clean.Append(' ');
            gap = false;
            clean.Append(rune.ToString());
        }
        var shown = new System.Text.StringBuilder();
        int count = 0;
        System.Globalization.TextElementEnumerator elements = System.Globalization.StringInfo.GetTextElementEnumerator(clean.ToString());
        while (elements.MoveNext())
        {
            if (++count > max)
                return shown.ToString().TrimEnd() + "\u2026";
            foreach (System.Text.Rune rune in elements.GetTextElement().EnumerateRunes().Take(MaxRunesPerChar))
                shown.Append(rune.ToString());
        }
        return cut ? shown.ToString().TrimEnd() + "\u2026" : shown.ToString();
    }

    private const int MaxMarks = 2;
    private const int MaxRunesPerChar = 8;
    private const int MaxUnitsPerChar = 8;

    private static readonly HashSet<int> Bullets =
        [0x2022, 0x25E6, 0x2023, 0x2043, 0x2219, 0x00B7, 0x25CF, 0x25CB, 0x25AA, 0x25AB, 0x25A0, 0x25A1, 0x25D8, 0x25D9,
         0x29BE, 0x29BF, 0x2981, 0x204C, 0x204D, 0x30FB, 0xFF65, 0x2027, 0x2E31, 0x2E33, 0x1427];

    internal static bool IsPlainCfgName(string name) => ConfigNames.IsPlain(name);
}

/// <summary>What applying a profile changed, and which of its mods aren't installed.</summary>
public sealed record ProfileApplyResult(IReadOnlyList<string> Enabled, IReadOnlyList<string> Disabled,
    IReadOnlyList<ProfileMod> Missing, IReadOnlyList<string> SettingsWritten);
