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
        var bySource = new Dictionary<string, List<(ModUnit Unit, PluginInfo Plugin, string? Nexus)>>(StringComparer.OrdinalIgnoreCase);
        foreach (ModUnit unit in units.Where(u => u.State != ModState.DevScript))
        {
            PluginInfo? plugin = unit.Main;
            if (plugin == null)
                continue;
            CatalogEntry? known = ModCatalog.FindByGuid(plugin.Guid);
            string? url = SourceUrl(plugin);
            if (url == null)
                continue;
            if (!bySource.TryGetValue(url, out var list))
                bySource[url] = list = [];
            list.Add((unit, plugin, ReleaseSources.HttpsOrNull(plugin.NexusUrl) ?? known?.NexusUrl));
        }

        var updates = new List<AvailableUpdate>();
        var errors = new List<string>();
        var notPublished = new List<string>();
        foreach ((string url, var mods) in bySource)
        {
            string json;
            try
            {
                json = await _http.GetStringAsync(ReleaseSources.RequestUrl(url), ct).ConfigureAwait(false);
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
                try { release = ReleaseSources.Parse(url, plugin.Guid, json); }
                catch (System.Text.Json.JsonException) { errors.Add($"{unit.Name}: the update source didn't answer with valid JSON."); continue; }

                if (release != null && VersionText.IsNewer(release.Version.ToString(), plugin.Version))
                    updates.Add(new AvailableUpdate(unit, release with { NexusUrl = release.NexusUrl ?? nexus }));
            }
        }
        return new Result(updates, errors, notPublished);
    }

    /// <summary>Where a plugin's releases are published: its update line, else its one-click list entry.</summary>
    public static string? SourceUrl(PluginInfo plugin) =>
        ReleaseSources.HttpsOrNull(plugin.UpdateUrl) ?? ModCatalog.FindByGuid(plugin.Guid)?.GitHubUrl;

    /// <summary>The latest release of an installed mod, for a reinstall. Null when it has no source or release.</summary>
    public async Task<ReleaseInfo?> LatestForAsync(ModUnit unit, CancellationToken ct = default)
    {
        if (unit.Main is not { } plugin || SourceUrl(plugin) is not { } url)
            return null;
        string json = await _http.GetStringAsync(ReleaseSources.RequestUrl(url), ct).ConfigureAwait(false);
        return ReleaseSources.Parse(url, plugin.Guid, json);
    }

    /// <summary>The latest GitHub release of a catalog mod, for a first install.</summary>
    public async Task<ReleaseInfo?> LatestAsync(CatalogEntry entry, CancellationToken ct = default)
    {
        string json = await _http.GetStringAsync(ReleaseSources.RequestUrl(entry.GitHubUrl), ct).ConfigureAwait(false);
        ReleaseInfo? release = ReleaseSources.Parse(entry.GitHubUrl, entry.Guid, json);
        return release == null ? null : release with { NexusUrl = entry.NexusUrl };
    }
}
