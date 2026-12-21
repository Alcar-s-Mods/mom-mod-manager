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
        _http.MaxResponseContentBufferSize = MaxAnswerBytes;
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MindOverMagicModManager", "1.0"));
        _cache = LoadCache(cacheFile);
    }

    /// <summary>Largest answer a request may return; downloads stream and aren't limited by it.</summary>
    public const int MaxAnswerBytes = 4 * 1024 * 1024;

    /// <summary>Largest answer kept in the cache.</summary>
    public const int MaxCachedChars = 1024 * 1024;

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
        if (response.Headers.ETag != null && body.Length <= MaxCachedChars)
        {
            lock (_lock)
            {
                _cache[url] = new CacheEntry(response.Headers.ETag.ToString(), body);
                SaveCache();
            }
        }
        return body;
    }

    /// <summary>Largest file a download may be.</summary>
    public const long MaxDownloadBytes = 1L << 30;

    /// <summary>
    /// Downloads a file (a release zip) to <paramref name="path"/>. With <paramref name="sha256"/>, a file that doesn't match it
    /// is deleted and <see cref="InvalidDataException"/> is thrown.
    /// </summary>
    public async Task DownloadAsync(string url, string path, string? sha256 = null, CancellationToken ct = default)
    {
        RequireHttps(url);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using HttpResponseMessage response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxDownloadBytes)
            throw new InvalidDataException("The download is larger than 1 GB, so it wasn't saved.");
        string actual;
        try
        {
            await using (FileStream file = File.Create(path))
            await using (Stream body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            {
                using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                byte[] buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await body.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > MaxDownloadBytes)
                        throw new InvalidDataException("The download is larger than 1 GB, so it wasn't saved.");
                    hash.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                }
                actual = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            }
            if (sha256 != null && !string.Equals(actual, sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The download doesn't match the checksum published with it, so it wasn't used. Try again later.");
        }
        catch
        {
            File.Delete(path);
            throw;
        }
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
