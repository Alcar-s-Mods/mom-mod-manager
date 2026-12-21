namespace ModManager.Core;

public enum LogLevel { Info, Warning, Error }

public sealed record LogLine(int Number, LogLevel Level, string Text);

/// <summary>Reads BepInEx's LogOutput.log and marks warnings and errors.</summary>
public static class LogScanner
{
    public static IReadOnlyList<LogLine> Read(string logFile)
    {
        if (!File.Exists(logFile))
            return [];
        // Opens the log with shared access while the game has it open.
        using var stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var lines = new List<LogLine>();
        LogLevel current = LogLevel.Info;
        int n = 0;
        while (reader.ReadLine() is { } text)
        {
            n++;
            if (text.StartsWith('['))
                current = Classify(text);
            lines.Add(new LogLine(n, current, text));
        }
        return lines;
    }

    /// <summary>
    /// Error and warning entries per mod, matched by the log source (BepInEx names a plugin's log
    /// after the plugin) or by the mod's assembly appearing in a stack trace.
    /// </summary>
    public static Dictionary<Mods.ModUnit, (int Errors, int Warnings)> CountByMod(IReadOnlyList<LogLine> lines, IEnumerable<Mods.ModUnit> units)
    {
        var result = new Dictionary<Mods.ModUnit, (int, int)>();
        var bySource = new Dictionary<string, Mods.ModUnit>(StringComparer.OrdinalIgnoreCase);
        var byAssembly = new List<(string Prefix, Mods.ModUnit Unit)>();
        foreach (Mods.ModUnit unit in units)
        {
            foreach (Mods.PluginInfo p in unit.Plugins)
            {
                bySource.TryAdd(p.Name, unit);
                bySource.TryAdd(p.Guid, unit);
                byAssembly.Add(("at " + Path.GetFileNameWithoutExtension(p.DllPath) + ".", unit));
            }
        }

        Mods.ModUnit? current = null;
        LogLevel level = LogLevel.Info;
        var counted = new HashSet<Mods.ModUnit>();
        foreach (LogLine line in lines)
        {
            if (line.Text.StartsWith('['))
            {
                level = line.Level;
                counted.Clear();
                current = null;
                int colon = line.Text.IndexOf(':'), close = line.Text.IndexOf(']');
                if (level != LogLevel.Info && colon > 0 && close > colon)
                    bySource.TryGetValue(line.Text[(colon + 1)..close].Trim(), out current);
                if (current != null)
                    Add(current);
            }
            else if (level != LogLevel.Info)
            {
                string t = line.Text.TrimStart();
                foreach ((string prefix, Mods.ModUnit unit) in byAssembly)
                    if (t.StartsWith(prefix, StringComparison.Ordinal))
                        Add(unit);
            }
        }
        return result;

        void Add(Mods.ModUnit unit)
        {
            if (!counted.Add(unit))
                return;
            result.TryGetValue(unit, out var c);
            result[unit] = level == LogLevel.Error ? (c.Item1 + 1, c.Item2) : (c.Item1, c.Item2 + 1);
        }
    }

    internal static LogLevel Classify(string line)
    {
        string head = line.Length > 24 ? line[..24] : line;
        if (head.StartsWith("[Error") || head.StartsWith("[Fatal"))
            return LogLevel.Error;
        if (head.StartsWith("[Warning"))
            return LogLevel.Warning;
        return LogLevel.Info;
    }
}
