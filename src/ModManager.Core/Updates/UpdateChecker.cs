using ModManager.Core.Catalog;
using ModManager.Core.Mods;

namespace ModManager.Core.Updates;

/// <summary>A newer version for an installed mod.</summary>
public sealed record AvailableUpdate(ModUnit Unit, ReleaseInfo Release);

/// <summary>
/// Looks up updates for every installed mod that names a source: its ModMenu.UpdateUrl line,
/// or the built-in list for Alcar's mods released before that line existed.
/// One request per distinct address.
/// </summary>
public sealed class UpdateChecker
{
    private readonly HttpFetcher _http;

    public UpdateChecker(HttpFetcher http) => _http = http;

    /// <param name="NotPublished">Mods whose update page has no public release yet (GitHub answers 404).</param>
    public sealed record Result(IReadOnlyList<AvailableUpdate> Updates, IReadOnlyList<string> Errors, IReadOnlyList<string> NotPublished);

    public async Task<Result> CheckAsync(IEnumerable<ModUnit> units, CancellationToken ct = default)
    {
        var bySource = new Dictionary<string, (Source Source, List<(ModUnit Unit, PluginInfo Plugin, string? Nexus)> Mods)>(StringComparer.OrdinalIgnoreCase);
        foreach (ModUnit unit in units.Where(u => u.State != ModState.DevScript))
        {
            PluginInfo? plugin = unit.Main;
            if (plugin == null || SourceOf(plugin) is not { } source)
                continue;
            CatalogEntry? known = ModCatalog.FindByGuid(plugin.Guid);
            if (!bySource.TryGetValue(source.RequestUrl, out var group))
                bySource[source.RequestUrl] = group = (source, []);
            group.Mods.Add((unit, plugin, ReleaseSources.HttpsOrNull(plugin.NexusUrl) ?? known?.NexusUrl));
        }

        var updates = new List<AvailableUpdate>();
        var errors = new List<string>();
        var notPublished = new List<string>();
        foreach ((Source source, var mods) in bySource.Values)
        {
            string json;
            try
            {
                json = await _http.GetStringAsync(source.RequestUrl, ct).ConfigureAwait(false);
            }
            catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                notPublished.AddRange(mods.Select(m => m.Unit.Name));
                continue;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or ArgumentException)
            {
                errors.Add($"{string.Join(", ", mods.Select(m => m.Unit.Name))}: {e.Message}");
                continue;
            }

            foreach ((ModUnit unit, PluginInfo plugin, string? nexus) in mods)
            {
                ReleaseInfo? release;
                try { release = source.Read(plugin.Guid, json); }
                catch (System.Text.Json.JsonException) { errors.Add($"{unit.Name}: the update source didn't answer with valid JSON."); continue; }

                if (release != null && VersionText.IsNewer(release.Version.ToString(), plugin.Version))
                    updates.Add(new AvailableUpdate(unit, release with { NexusUrl = release.NexusUrl ?? nexus }));
            }
        }
        return new Result(updates, errors, notPublished);
    }

    /// <summary>
    /// Where a mod's releases are read: <paramref name="UpdateUrl"/> is the source as written, <paramref name="RequestUrl"/> the address asked.
    /// A pinned list entry gives its reviewed release and checksum.
    /// </summary>
    public sealed record Source(string UpdateUrl, string RequestUrl, string? PinnedSha256)
    {
        public ReleaseInfo? Read(string guid, string json)
        {
            ReleaseInfo? release = ReleaseSources.Parse(UpdateUrl, guid, json);
            return release != null && PinnedSha256 != null ? release with { Sha256 = PinnedSha256 } : release;
        }

        public static Source For(CatalogEntry entry) => entry.IsPinned
            ? new Source(entry.GitHubUrl, ReleaseSources.TagUrl(entry.GitHubUrl, entry.Tag!), entry.Sha256)
            : new Source(entry.GitHubUrl, ReleaseSources.RequestUrl(entry.GitHubUrl), null);
    }

    /// <summary>
    /// A plugin's release source: its pinned list entry, else its update line, else its list entry.
    /// A pin never overrides an update line on another owner's GitHub repository.
    /// </summary>
    public static Source? SourceOf(PluginInfo plugin)
    {
        CatalogEntry? known = ModCatalog.FindByGuid(plugin.Guid);
        string? own = ReleaseSources.HttpsOrNull(plugin.UpdateUrl);
        bool otherOwner = own != null && known != null &&
                          !string.Equals(ReleaseSources.HostedOwner(own), ReleaseSources.GitHubOwner(known.GitHubUrl), StringComparison.OrdinalIgnoreCase);
        if (known is { IsPinned: true } && !otherOwner)
            return Source.For(known);
        if (ReleaseSources.HttpsOrNull(plugin.UpdateUrl) is { } url)
            return new Source(url, ReleaseSources.RequestUrl(url), null);
        return known == null ? null : Source.For(known);
    }

    /// <summary>Where a plugin's releases are published: its update line, else its one-click list entry.</summary>
    public static string? SourceUrl(PluginInfo plugin) => SourceOf(plugin)?.UpdateUrl;

    /// <summary>The latest release of an installed mod, for a reinstall. Null when it has no source or release.</summary>
    public async Task<ReleaseInfo?> LatestForAsync(ModUnit unit, CancellationToken ct = default)
    {
        if (unit.Main is not { } plugin || SourceOf(plugin) is not { } source)
            return null;
        string json = await _http.GetStringAsync(source.RequestUrl, ct).ConfigureAwait(false);
        return source.Read(plugin.Guid, json);
    }

    /// <summary>The GitHub release of a catalog mod for a first install: its pinned release, else its latest.</summary>
    public async Task<ReleaseInfo?> LatestAsync(CatalogEntry entry, CancellationToken ct = default)
    {
        ReleaseInfo? release = await ReadAsync(Source.For(entry), entry.Guid, ct).ConfigureAwait(false);
        return release == null ? null : release with { NexusUrl = entry.NexusUrl };
    }

    /// <summary>The release a source offers for <paramref name="guid"/>.</summary>
    public async Task<ReleaseInfo?> ReadAsync(Source source, string guid, CancellationToken ct = default)
    {
        string json = await _http.GetStringAsync(source.RequestUrl, ct).ConfigureAwait(false);
        return source.Read(guid, json);
    }
}
