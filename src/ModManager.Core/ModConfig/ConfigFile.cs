using System.Text.RegularExpressions;

namespace ModManager.Core.ModConfig;

/// <summary>One setting in a BepInEx .cfg file, with the documentation BepInEx writes above it.</summary>
public sealed class ConfigEntry
{
    internal int LineIndex { get; init; }

    public required string Section { get; init; }
    public required string Key { get; init; }
    public string Value { get; set; } = "";
    public string Description { get; init; } = "";
    public string Type { get; init; } = "";
    public string? DefaultValue { get; init; }
    /// <summary>Allowed values ("Acceptable values"), or empty when any value is allowed.</summary>
    public IReadOnlyList<string> AcceptableValues { get; init; } = [];
    /// <summary>Several allowed values may be combined, separated by commas (flag enums).</summary>
    public bool AllowsMultiple { get; init; }
    public string? RangeMin { get; init; }
    public string? RangeMax { get; init; }

    public bool IsBoolean => Type.Equals("Boolean", StringComparison.OrdinalIgnoreCase);
    public bool IsChoice => AcceptableValues.Count > 0 && !AllowsMultiple;
    public bool IsDefault => DefaultValue != null && string.Equals(Value, DefaultValue, StringComparison.Ordinal);
}

/// <summary>
/// Reads and writes a BepInEx 5 .cfg file. Only the value part of changed lines is rewritten,
/// so comments, order and unknown lines stay as they were.
/// </summary>
public sealed partial class ConfigFile
{
    private readonly List<string> _lines;

    public string Path { get; }
    public IReadOnlyList<ConfigEntry> Entries { get; }

    private ConfigFile(string path, List<string> lines, List<ConfigEntry> entries)
    {
        Path = path;
        _lines = lines;
        Entries = entries;
    }

    [GeneratedRegex(@"^\s*\[(?<name>[^\]]+)\]\s*$")]
    private static partial Regex SectionLine();

    [GeneratedRegex(@"^(?<key>[^#=][^=]*?)\s*=\s?(?<value>.*)$")]
    private static partial Regex ValueLine();

    [GeneratedRegex(@"^From (?<min>\S+) to (?<max>\S+)$")]
    private static partial Regex Range();

    public static ConfigFile Load(string path) => Parse(path, File.ReadAllLines(path).ToList());

    public static ConfigFile Parse(string path, List<string> lines)
    {
        var entries = new List<ConfigEntry>();
        string section = "";
        var description = new List<string>();
        string type = "";
        string? def = null;
        List<string> acceptable = [];
        bool multiple = false;
        string? min = null, max = null;

        void Reset()
        {
            description.Clear();
            type = "";
            def = null;
            acceptable = [];
            multiple = false;
            min = max = null;
        }

        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i].TrimEnd();
            Match m;
            if ((m = SectionLine().Match(line)).Success)
            {
                section = m.Groups["name"].Value.Trim();
                Reset();
            }
            else if (line.StartsWith("## "))
            {
                if (!line.StartsWith("## Settings file was created by") && !line.StartsWith("## Plugin GUID:"))
                    description.Add(line[3..]);
            }
            else if (line.StartsWith("# "))
            {
                string meta = line[2..];
                if (meta.StartsWith("Setting type: "))
                    type = meta["Setting type: ".Length..].Trim();
                else if (meta.StartsWith("Default value:"))
                    def = meta["Default value:".Length..].Trim();
                else if (meta.StartsWith("Acceptable values: "))
                    acceptable = meta["Acceptable values: ".Length..].Split(',').Select(v => v.Trim()).Where(v => v.Length > 0).ToList();
                else if (meta.StartsWith("Multiple values can be set"))
                    multiple = true;
                else if (meta.StartsWith("Acceptable value range: ") && (m = Range().Match(meta["Acceptable value range: ".Length..].Trim())).Success)
                    (min, max) = (m.Groups["min"].Value, m.Groups["max"].Value);
            }
            else if (section.Length > 0 && (m = ValueLine().Match(line)).Success)
            {
                entries.Add(new ConfigEntry
                {
                    LineIndex = i,
                    Section = section,
                    Key = m.Groups["key"].Value.Trim(),
                    Value = m.Groups["value"].Value.Trim(),
                    Description = string.Join(Environment.NewLine, description),
                    Type = type,
                    DefaultValue = def,
                    AcceptableValues = acceptable,
                    AllowsMultiple = multiple,
                    RangeMin = min,
                    RangeMax = max,
                });
                Reset();
            }
        }
        return new ConfigFile(path, lines, entries);
    }

    /// <summary>The file text with the current values of every entry.</summary>
    public IReadOnlyList<string> Render()
    {
        var lines = new List<string>(_lines);
        foreach (ConfigEntry e in Entries)
            lines[e.LineIndex] = $"{e.Key} = {e.Value}";
        return lines;
    }

    /// <summary>Writes the file, keeping a copy of the previous one beside it as .cfg.bak.</summary>
    public void Save()
    {
        if (File.Exists(Path))
            File.Copy(Path, Path + ".bak", overwrite: true);
        File.WriteAllLines(Path, Render());
    }

    /// <summary>Checks a value against the entry's type, range and allowed values. Null when it is fine.</summary>
    public static string? Validate(ConfigEntry e, string value)
    {
        if (e.IsBoolean && !bool.TryParse(value, out _))
            return "Use true or false.";
        if (e.IsChoice && !e.AcceptableValues.Contains(value))
            return "Choose one of: " + string.Join(", ", e.AcceptableValues);
        if (e.AllowsMultiple && e.AcceptableValues.Count > 0 &&
            value.Split(',').Select(v => v.Trim()).Any(v => v.Length > 0 && !e.AcceptableValues.Contains(v)))
            return "Use these values, separated by commas: " + string.Join(", ", e.AcceptableValues);
        bool isInt = e.Type is "Int32" or "Int64" or "Int16" or "Byte" or "UInt32" or "UInt64";
        bool isNumber = isInt || e.Type is "Single" or "Double" or "Decimal";
        if (isNumber)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (!double.TryParse(value, System.Globalization.NumberStyles.Float, inv, out double n) || (isInt && n != Math.Floor(n)))
                return isInt ? "Use a whole number." : "Use a number, with a dot for decimals.";
            if (e.RangeMin != null && double.TryParse(e.RangeMin, System.Globalization.NumberStyles.Float, inv, out double lo) && n < lo ||
                e.RangeMax != null && double.TryParse(e.RangeMax, System.Globalization.NumberStyles.Float, inv, out double hi) && n > hi)
                return $"Use a value from {e.RangeMin} to {e.RangeMax}.";
        }
        return null;
    }
}
