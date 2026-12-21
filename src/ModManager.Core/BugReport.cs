using System.Text;
using System.Text.RegularExpressions;

namespace ModManager.Core;

/// <summary>One installed mod as listed in a bug report.</summary>
public sealed record ReportMod(string Name, string Version, string Guid, string State, IReadOnlyList<string> Problems);

/// <summary>Everything a bug report lists.</summary>
public sealed record ReportInput(
    string ManagerVersion,
    string Windows,
    string Game,
    string BepInEx,
    bool LoaderEnabled,
    IReadOnlyList<ReportMod> Mods,
    IReadOnlyList<LogLine> Log,
    IReadOnlyList<string> PrivatePaths,
    IReadOnlyList<string>? ManagerProblems = null);

/// <summary>Builds a plain-text bug report with no personal paths.</summary>
public static partial class BugReport
{
    public const int MaxLogLines = 60;

    public static string Build(ReportInput input)
    {
        var text = new StringBuilder();
        text.AppendLine("Mind Over Magic Mod Manager bug report");
        text.AppendLine($"Mod Manager: {input.ManagerVersion}");
        text.AppendLine($"Windows: {input.Windows}");
        text.AppendLine($"Game: {input.Game}");
        text.AppendLine($"BepInEx: {input.BepInEx}{(input.LoaderEnabled ? "" : " (mods turned off)")}");
        text.AppendLine();
        text.AppendLine($"Mods ({input.Mods.Count}):");
        foreach (ReportMod mod in input.Mods.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
        {
            string version = mod.Version.Length > 0 ? $" {mod.Version}" : "";
            text.AppendLine($"- {mod.Name}{version} [{mod.Guid}] {mod.State}");
            foreach (string problem in mod.Problems)
                text.AppendLine($"    ! {problem}");
        }
        text.AppendLine();
        IReadOnlyList<string> errors = ErrorLines(input.Log);
        if (errors.Count == 0)
        {
            text.AppendLine("Last game log: no errors or warnings.");
        }
        else
        {
            text.AppendLine("Errors and warnings in the last game log:");
            foreach (string line in errors)
                text.AppendLine(line);
        }
        if (input.ManagerProblems is { Count: > 0 } problems)
        {
            text.AppendLine();
            text.AppendLine("Mod Manager warnings and errors:");
            foreach (string entry in problems)
                text.AppendLine(entry);
        }
        return Scrub(text.ToString().TrimEnd(), input.PrivatePaths);
    }

    /// <summary>Warning and error entries from the log, newest last, at most <see cref="MaxLogLines"/> lines.</summary>
    public static IReadOnlyList<string> ErrorLines(IReadOnlyList<LogLine> log)
    {
        List<string> lines = log.Where(l => l.Level != LogLevel.Info).Select(l => l.Text).ToList();
        return lines.Count <= MaxLogLines ? lines : ["(earlier lines left out)", .. lines.Skip(lines.Count - MaxLogLines)];
    }

    /// <summary>Replaces the given folders, the user profile and any user name in a path with placeholders.</summary>
    public static string Scrub(string text, IReadOnlyList<string> privatePaths)
    {
        foreach (string path in privatePaths.Where(p => p.Length > 3).OrderByDescending(p => p.Length))
        {
            string trimmed = path.TrimEnd('\\', '/');
            text = text.Replace(trimmed, Placeholder(trimmed), StringComparison.OrdinalIgnoreCase);
        }
        return UserFolder().Replace(text, "$1<user>");
    }

    private static string Placeholder(string path) =>
        path.EndsWith("MindOverMagic", StringComparison.OrdinalIgnoreCase) ? "<game folder>" : "<folder>";

    [GeneratedRegex(@"([A-Za-z]:[\\/]+Users[\\/]+)[^\\/\s""']+", RegexOptions.IgnoreCase)]
    private static partial Regex UserFolder();
}
