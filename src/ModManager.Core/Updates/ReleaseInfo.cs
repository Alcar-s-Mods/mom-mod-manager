using System.Text.Json;
using System.Text.RegularExpressions;

namespace ModManager.Core.Updates;

/// <summary>A version a source offers: where to read about it and, for GitHub releases, the zip to install and its SHA-256.</summary>
public sealed record ReleaseInfo(Version Version, string? PageUrl, string? DownloadUrl, string? NexusUrl, string? Notes = null, string? Sha256 = null);

/// <summary>
/// Reads the same three answers Mod Menu reads from a mod's ModMenu.UpdateUrl:
/// a GitHub repository's latest release, a list { "mods": [ { "guid", "version", "github", "nexus" } ] },
/// or one mod { "version", "url" }.
/// </summary>
public static partial class ReleaseSources
{
    [GeneratedRegex(@"^https://github\.com/([A-Za-z0-9-]{1,39})/([A-Za-z0-9._-]{1,100}?)(?:\.git)?/?$", RegexOptions.IgnoreCase)]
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

    /// <summary>GitHub's API address for one tagged release of a repository.</summary>
    public static string TagUrl(string repoUrl, string tag)
    {
        Match m = GitHubRepo().Match(repoUrl.Trim());
        if (!m.Success)
            throw new ArgumentException($"Not a GitHub repository: {repoUrl}");
        return $"https://api.github.com/repos/{m.Groups[1].Value}/{m.Groups[2].Value}/releases/tags/{Uri.EscapeDataString(tag)}";
    }

    /// <summary>The GitHub owner of a repository address, or null.</summary>
    public static string? GitHubOwner(string repoUrl)
    {
        Match m = GitHubRepo().Match(repoUrl.Trim());
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>The GitHub owner behind an address on github.com or raw.githubusercontent.com; null for any other host.</summary>
    public static string? HostedOwner(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri) || uri.Segments.Length < 2)
            return null;
        bool github = uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                      uri.Host.Equals("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase);
        return github ? uri.Segments[1].TrimEnd('/') : null;
    }

    /// <summary>Whether <paramref name="name"/> contains <paramref name="word"/> once look-alike characters are folded (1, i, |, ! to l; 0 to o; 4, @ to a; 3 to e; 5, $ to s; 7 to t; 8 to b; separators dropped).</summary>
    public static bool LooksLike(string name, string word)
    {
        static string Fold(string s) => new(s.ToLowerInvariant()
            .Where(c => c is not ('-' or '_' or '.'))
            .Select(c => c switch
            {
                '1' or 'i' or '|' or '!' => 'l',
                '0' => 'o',
                '4' or '@' => 'a',
                '3' => 'e',
                '5' or '$' => 's',
                '7' => 't',
                '8' => 'b',
                _ => c,
            }).ToArray());
        return Fold(name).Contains(Fold(word), StringComparison.Ordinal);
    }

    /// <summary>A lowercase 64-digit SHA-256, or null.</summary>
    public static string? Sha256OrNull(string? text)
    {
        text = text?.Trim().ToLowerInvariant();
        if (text != null && text.StartsWith("sha256:", StringComparison.Ordinal))
            text = text["sha256:".Length..];
        return text is { Length: 64 } && text.All(Uri.IsHexDigit) ? text : null;
    }

    /// <summary>The offered version for <paramref name="guid"/>, or null if the answer doesn't name one.</summary>
    public static ReleaseInfo? Parse(string updateUrl, string guid, string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        if (IsGitHubRepo(updateUrl))
        {
            (string? zip, string? sha) = ZipAssetWithDigest(root);
            return Make(Str(root, "tag_name"), Str(root, "html_url"), zip, null, Str(root, "body")) is { } r ? r with { Sha256 = sha } : null;
        }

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
    internal static string? ZipAsset(JsonElement release, Regex? namePattern = null) => ZipAssetWithDigest(release, namePattern).Url;

    /// <summary>The first .zip attached to a GitHub release, with the SHA-256 GitHub publishes for it.</summary>
    internal static (string? Url, string? Sha256) ZipAssetWithDigest(JsonElement release, Regex? namePattern = null)
    {
        if (!release.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
            return (null, null);
        foreach (JsonElement asset in assets.EnumerateArray())
        {
            string? name = Str(asset, "name");
            if (name != null && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                (namePattern == null || namePattern.IsMatch(name)))
                return (HttpsOrNull(Str(asset, "browser_download_url")), Sha256OrNull(Str(asset, "digest")));
        }
        return (null, null);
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
