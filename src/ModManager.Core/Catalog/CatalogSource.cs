using System.Text.Json;
using ModManager.Core.Updates;

namespace ModManager.Core.Catalog;

/// <summary>
/// The one-click install list, read from a small public JSON file so mods can be added without a
/// new release of the manager. The built-in list is used when the file can't be read.
/// <code>
/// { "format": 1, "mods": [ { "guid": "...", "name": "...", "description": "...",
///   "author": "Name" (optional; the GitHub owner when missing), "github": "https://github.com/owner/repo", "nexus": "https://www.nexusmods.com/mindovermagic/mods/1",
///   "tag": "v1.0.0", "sha256": "..." (the reviewed release and its zip's SHA-256) } ] }
/// </code>
/// Entries need a GUID, a name and a GitHub repository address; anything else is skipped.
/// Entries outside <see cref="ModCatalog.TrustedOwner"/> also need a tag and SHA-256, so only a reviewed release installs.
/// </summary>
public static class CatalogSource
{
    public const int CurrentFormat = 1;

    /// <summary>Where the published list lives.</summary>
    public const string DefaultUrl = "https://raw.githubusercontent.com/Alcar-s-Mods/.github/main/mod-manager/catalog.json";

    public sealed record Result(IReadOnlyList<CatalogEntry> Entries, bool FromOnline, string? Error);

    public static async Task<Result> LoadAsync(HttpFetcher http, string url = DefaultUrl, CancellationToken ct = default)
    {
        try
        {
            string json = await http.GetStringAsync(url, ct).ConfigureAwait(false);
            IReadOnlyList<CatalogEntry> entries = Parse(json);
            return entries.Count > 0 ? new Result(entries, true, null) : new Result(ModCatalog.Entries, false, "The online list is empty.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException)
        {
            return new Result(ModCatalog.Entries, false, e.Message);
        }
    }

    public static IReadOnlyList<CatalogEntry> Parse(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.TryGetProperty("format", out JsonElement f) && f.TryGetInt32(out int format) && format > CurrentFormat)
            throw new InvalidDataException("The online mod list needs a newer version of the manager.");
        if (!root.TryGetProperty("mods", out JsonElement mods) || mods.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("The online mod list has no \"mods\" array.");

        var list = new List<CatalogEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement m in mods.EnumerateArray())
        {
            string? guid = ReleaseSources.Str(m, "guid")?.Trim();
            string? name = ReleaseSources.Str(m, "name") is { } n ? Profiles.Profile.OneLine(n, 60) : null;
            string? github = ReleaseSources.HttpsOrNull(ReleaseSources.Str(m, "github"));
            if (string.IsNullOrEmpty(guid) || string.IsNullOrEmpty(name) || github == null ||
                !ReleaseSources.IsGitHubRepo(github) || !seen.Add(guid))
                continue;
            string author = ReleaseSources.Str(m, "author") is { } rawAuthor && Profiles.Profile.OneLine(rawAuthor, 40) is { Length: > 0 } a ? a
                : ModCatalog.Entries.FirstOrDefault(e => e.Guid.Equals(guid, StringComparison.OrdinalIgnoreCase))?.Author
                  ?? new Uri(github).Segments[1].TrimEnd('/');
            string? tag = ReleaseSources.Str(m, "tag")?.Trim() is { Length: > 0 } t ? t : null;
            string? sha = ReleaseSources.Sha256OrNull(ReleaseSources.Str(m, "sha256"));
            bool trusted = string.Equals(ReleaseSources.GitHubOwner(github), ModCatalog.TrustedOwner, StringComparison.OrdinalIgnoreCase);
            if ((tag == null) != (sha == null) || !trusted && tag == null)
                continue;
            list.Add(new CatalogEntry(guid, name, author, Shorten(Profiles.Profile.OneLine(ReleaseSources.Str(m, "description") ?? "", 200)), github,
                ReleaseSources.HttpsOrNull(ReleaseSources.Str(m, "nexus")), tag, sha));
        }
        return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Descriptions show on one line in the list; longer ones are cut with an ellipsis.</summary>
    public const int MaxDescription = 100;

    public static string Shorten(string text) =>
        text.Length <= MaxDescription ? text : text[..(MaxDescription - 1)].TrimEnd() + "\u2026";
}
