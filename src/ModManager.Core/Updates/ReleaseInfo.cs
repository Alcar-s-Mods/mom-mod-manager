using System.Text.Json;
using System.Text.RegularExpressions;

namespace ModManager.Core.Updates;

/// <summary>A version a source offers: where to read about it and, for GitHub releases, the zip to install.</summary>
public sealed record ReleaseInfo(Version Version, string? PageUrl, string? DownloadUrl, string? NexusUrl, string? Notes = null);

/// <summary>
/// Reads the same three answers Mod Menu reads from a mod's ModMenu.UpdateUrl:
/// a GitHub repository's latest release, a list { "mods": [ { "guid", "version", "github", "nexus" } ] },
/// or one mod { "version", "url" }.
/// </summary>
public static partial class ReleaseSources
{
    [GeneratedRegex(@"^https://github\.com/([A-Za-z0-9-]+)/([A-Za-z0-9._-]+?)(?:\.git)?/?$", RegexOptions.IgnoreCase)]
    private static partial Regex GitHubRepo();

    /// <summary>The address to request for a mod's update URL: GitHub's API for a repository, else the URL itself.</summary>
    public static string RequestUrl(string updateUrl)
    {
        Match m = GitHubRepo().Match(updateUrl.Trim());
        return m.Success
            ? $"https://api.github.com/repos/{m.Groups[1].Value}/{m.Groups[2].Value}/releases/latest"
            : updateUrl.Trim();
    }

    public static bool IsGitHubRepo(string url) => GitHubRepo().IsMatch(url.Trim());

    /// <summary>The offered version for <paramref name="guid"/>, or null if the answer doesn't name one.</summary>
    public static ReleaseInfo? Parse(string updateUrl, string guid, string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        if (IsGitHubRepo(updateUrl))
            return Make(Str(root, "tag_name"), Str(root, "html_url"), ZipAsset(root), null, Str(root, "body"));

        if (root.TryGetProperty("mods", out JsonElement mods) && mods.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement mod in mods.EnumerateArray())
                if (string.Equals(Str(mod, "guid"), guid, StringComparison.OrdinalIgnoreCase))
                    return Make(Str(mod, "version"), Str(mod, "github") ?? Str(mod, "url"), null, Str(mod, "nexus"), Str(mod, "notes"));
            return null;
        }

        return Make(Str(root, "version"), Str(root, "url"), null, null, Str(root, "notes"));
    }

    /// <summary>The first .zip attached to a GitHub release.</summary>
    internal static string? ZipAsset(JsonElement release, Regex? namePattern = null)
    {
        if (!release.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
            return null;
        foreach (JsonElement asset in assets.EnumerateArray())
        {
            string? name = Str(asset, "name");
            if (name != null && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                (namePattern == null || namePattern.IsMatch(name)))
                return HttpsOrNull(Str(asset, "browser_download_url"));
        }
        return null;
    }

    private static ReleaseInfo? Make(string? version, string? page, string? download, string? nexus, string? notes = null) =>
        VersionText.TryParse(version, out Version v) ? new ReleaseInfo(v, HttpsOrNull(page), download, HttpsOrNull(nexus), PlainNotes(notes)) : null;

    private const int MaxNotes = 2000;

    /// <summary>Release notes as plain text: Markdown marks removed, blank runs collapsed, length capped.</summary>
    public static string? PlainNotes(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return null;
        var lines = new List<string>();
        foreach (string raw in ChangesSection(markdown.Replace("\r\n", "\n").Split('\n')))
        {
            string line = raw.TrimEnd();
            line = HeadingMark().Replace(line, "");
            line = ListMark().Replace(line, "• ");
            line = LinkMark().Replace(line, "$1");
            line = line.Replace("**", "").Replace("__", "").Replace("`", "");
            if (line.Length == 0 && (lines.Count == 0 || lines[^1].Length == 0))
                continue;
            lines.Add(line);
        }
        string text = string.Join("\n", lines).Trim();
        if (text.Length == 0)
            return null;
        return text.Length <= MaxNotes ? text : text[..MaxNotes].TrimEnd() + "…";
    }

    /// <summary>The lines under a "What's new", "Changes" or "Changelog" heading, up to the next heading or the first paragraph after its list; all lines when there is no such heading.</summary>
    private static IEnumerable<string> ChangesSection(string[] lines)
    {
        int start = Array.FindIndex(lines, l => IsHeading(l) && ChangesTitle().IsMatch(HeadingText(l)));
        if (start < 0)
            return lines;
        var section = new List<string>();
        bool inList = false, blank = false;
        for (int i = start + 1; i < lines.Length; i++)
        {
            string line = lines[i];
            if (IsHeading(line))
                break;
            if (line.Trim().Length == 0) { blank = true; section.Add(line); continue; }
            bool item = ListMark().IsMatch(line) || char.IsWhiteSpace(line[0]);
            if (inList && blank && !item)
                break;
            inList |= item;
            blank = false;
            section.Add(line);
        }
        return section.Count > 0 ? section : lines;
    }

    private static bool IsHeading(string line) => HeadingMark().IsMatch(line) || BoldLine().IsMatch(line.Trim());

    private static string HeadingText(string line) => HeadingMark().Replace(line, "").Replace("**", "").Replace("__", "").Trim().TrimEnd(':');

    [GeneratedRegex(@"^(\*\*|__)[^*_]+(\*\*|__):?$")]
    private static partial Regex BoldLine();

    [GeneratedRegex(@"^(what'?s new|what’s new|changes|changelog|change log)$", RegexOptions.IgnoreCase)]
    private static partial Regex ChangesTitle();

    [GeneratedRegex(@"^\s{0,3}#{1,6}\s+")]
    private static partial Regex HeadingMark();

    [GeneratedRegex(@"^\s*[-*+]\s+")]
    private static partial Regex ListMark();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
    private static partial Regex LinkMark();

    internal static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>Only https addresses are ever requested or opened.</summary>
    public static string? HttpsOrNull(string? url)
    {
        url = url?.Trim();
        return url != null && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(url, UriKind.Absolute, out _)
            ? url : null;
    }
}
