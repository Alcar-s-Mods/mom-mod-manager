using System.IO.Compression;
using System.Net;
using ModManager.Core;
using ModManager.Core.Game;

namespace ModManager.Tests;

/// <summary>A throwaway game folder and app-data folder for one test.</summary>
public sealed class Sandbox : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "mmtest-" + Guid.NewGuid().ToString("N"));
    public GameInstall Game { get; }
    public AppPaths Paths { get; }

    public static string FakeDll => Path.Combine(AppContext.BaseDirectory, "fixtures", "FakePlugin.dll");

    public Sandbox()
    {
        string game = Path.Combine(Root, "MindOverMagic");
        Directory.CreateDirectory(Path.Combine(game, GameInstall.DataFolderName));
        Directory.CreateDirectory(Path.Combine(game, "BepInEx", "plugins"));
        Game = new GameInstall(game);
        Paths = new AppPaths(Path.Combine(Root, "appdata"));
    }

    public string Zip(string name, params (string Path, string? CopyFrom)[] entries)
    {
        string zip = System.IO.Path.Combine(Root, name);
        using ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create);
        foreach ((string path, string? from) in entries)
        {
            if (from == null || from.StartsWith('='))
            {
                // null: placeholder text; "=..." : the text after '='.
                using var w = new StreamWriter(archive.CreateEntry(path).Open());
                w.Write(from == null ? "text" : from[1..]);
            }
            else
            {
                archive.CreateEntryFromFile(from, path);
            }
        }
        return zip;
    }

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); } catch (IOException) { }
    }
}

/// <summary>Answers HTTP requests from a dictionary of URL to body.</summary>
public sealed class FakeHttp(Dictionary<string, string> bodies) : HttpMessageHandler
{
    public List<string> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        string url = request.RequestUri!.ToString();
        Requests.Add(url);
        return Task.FromResult(bodies.TryGetValue(url, out string? body)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
