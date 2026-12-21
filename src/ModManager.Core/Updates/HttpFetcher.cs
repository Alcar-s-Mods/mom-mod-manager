using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ModManager.Core.Updates;

/// <summary>
/// Plain anonymous GET requests with an ETag cache; an unchanged answer costs nothing
/// against GitHub's limit of 60 requests an hour. Nothing about the player or their mods is sent.
/// </summary>
public sealed class HttpFetcher : IDisposable
{
    private sealed record CacheEntry(string ETag, string Body);

    private readonly HttpClient _http;
    private readonly string _cacheFile;
    private readonly Dictionary<string, CacheEntry> _cache;
    private readonly object _lock = new();

    public HttpFetcher(string cacheFile, HttpMessageHandler? handler = null)
    {
        _cacheFile = cacheFile;
        _http = handler == null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(20);
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MindOverMagicModManager", "1.0"));
        _cache = LoadCache(cacheFile);
    }

    /// <summary>The body at <paramref name="url"/>, from the cache when the server says it hasn't changed.</summary>
    public async Task<string> GetStringAsync(string url, CancellationToken ct = default)
    {
        RequireHttps(url);
#if TEST_BUILD
        if (Testing.TestSwitches.RateLimited)
            throw new HttpRequestException("GitHub's hourly limit for update checks was reached. Try again later.");
        if (Testing.TestSwitches.NoReleases && url.Contains("/releases/latest", StringComparison.OrdinalIgnoreCase))
            throw new HttpRequestException("Response status code does not indicate success: 404 (Not Found).", null, HttpStatusCode.NotFound);
#endif
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (url.StartsWith("https://api.github.com/", StringComparison.OrdinalIgnoreCase))
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        CacheEntry? cached;
        lock (_lock)
            _cache.TryGetValue(url, out cached);
        if (cached != null)
            request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(cached.ETag));

        using HttpResponseMessage response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotModified && cached != null)
            return cached.Body;
        bool limited = response.StatusCode == HttpStatusCode.TooManyRequests ||
                       response.StatusCode == HttpStatusCode.Forbidden &&
                       response.Headers.TryGetValues("x-ratelimit-remaining", out var left) && left.FirstOrDefault() == "0";
        if (limited)
        {
            if (cached != null)
                return cached.Body;
            throw new HttpRequestException("GitHub's hourly limit for update checks was reached. Try again later.");
        }
        response.EnsureSuccessStatusCode();

        string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (response.Headers.ETag != null)
        {
            lock (_lock)
            {
                _cache[url] = new CacheEntry(response.Headers.ETag.ToString(), body);
                SaveCache();
            }
        }
        return body;
    }

    /// <summary>Downloads a file (a release zip) to <paramref name="path"/>.</summary>
    public async Task DownloadAsync(string url, string path, CancellationToken ct = default)
    {
        RequireHttps(url);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using HttpResponseMessage response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using FileStream file = File.Create(path);
        await response.Content.CopyToAsync(file, ct).ConfigureAwait(false);
    }

    private static void RequireHttps(string url)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Only https addresses are used: {url}");
    }

    private static Dictionary<string, CacheEntry> LoadCache(string file)
    {
        try
        {
            if (File.Exists(file))
                return JsonSerializer.Deserialize<Dictionary<string, CacheEntry>>(File.ReadAllText(file)) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException) { }
        return [];
    }

    private void SaveCache()
    {
        try { File.WriteAllText(_cacheFile, JsonSerializer.Serialize(_cache)); }
        catch (IOException) { }
    }

    public void Dispose() => _http.Dispose();
}
