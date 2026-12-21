using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModManager.Core.Game;
using ModManager.Core.Install;
using ModManager.Core.Updates;

namespace ModManager.Core.BepInEx;

public sealed record BepInExStatus(bool Installed, string? Version, bool HasRunOnce)
{
    public string Describe() => !Installed ? "BepInEx is not installed"
        : $"BepInEx {Version ?? "(unknown version)"}{(HasRunOnce ? "" : " (start the game once to finish setup)")}";
}

/// <summary>Checks and installs BepInEx 5 (Mono, Windows x64), the loader every mod needs.</summary>
public static partial class BepInExSetup
{
    private const string ReleasesUrl = "https://api.github.com/repos/BepInEx/BepInEx/releases?per_page=30";

    // 5.4.23+ name it BepInEx_win_x64_5.4.23.x.zip; older 5.4 releases used BepInEx_x64_5.4.x.zip.
    [GeneratedRegex(@"^BepInEx_(win_)?x64_5\.[\d.]+\.zip$", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsX64Asset();

    public static BepInExStatus Status(GameInstall game)
    {
        string core = Path.Combine(game.BepInEx, "core", "BepInEx.dll");
        bool installed = File.Exists(core) && File.Exists(Path.Combine(game.Root, "winhttp.dll"));
        string? version = null;
        if (File.Exists(core))
        {
            try { version = AssemblyName.GetAssemblyName(core).Version?.ToString(); }
            catch (Exception e) when (e is BadImageFormatException or IOException) { }
        }
        // BepInEx creates the config folder and log the first time the game starts with it.
        bool ran = Directory.Exists(game.Config) || File.Exists(game.LogFile);
        return new BepInExStatus(installed, version, ran);
    }

    private const string DoorstopConfig = "doorstop_config.ini";

    [GeneratedRegex(@"^(\s*enabled\s*=\s*)(true|false)(.*)$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex DoorstopEnabled();

    /// <summary>
    /// Whether BepInEx loads when the game starts (doorstop_config.ini "enabled"), or null when
    /// there is no such setting. Turning it off plays the game without any mods, nothing uninstalled.
    /// </summary>
    public static bool? IsLoaderEnabled(GameInstall game)
    {
        string ini = Path.Combine(game.Root, DoorstopConfig);
        if (!File.Exists(ini))
            return null;
        Match m = DoorstopEnabled().Match(File.ReadAllText(ini));
        return m.Success ? m.Groups[2].Value.Equals("true", StringComparison.OrdinalIgnoreCase) : null;
    }

    public static void SetLoaderEnabled(GameInstall game, bool enabled)
    {
        string ini = Path.Combine(game.Root, DoorstopConfig);
        string text = File.ReadAllText(ini);
        Match m = DoorstopEnabled().Match(text);
        if (!m.Success)
            throw new InvalidOperationException($"{DoorstopConfig} has no \"enabled\" setting.");
        string line = m.Groups[1].Value + (enabled ? "true" : "false") + m.Groups[3].Value;
        File.WriteAllText(ini, text[..m.Index] + line + text[(m.Index + m.Length)..]);
    }

    /// <summary>A download the manager installs only at this exact version and SHA-256.</summary>
    public sealed record PinnedDownload(string Version, string Url, string Sha256);

    /// <summary>The tested BepInEx 5 for Windows x64. Newer releases are shown, not installed, until a manager update moves this pin.</summary>
    public static readonly PinnedDownload Tested = new("5.4.23.6",
        "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip",
        "6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755");

    /// <summary>The tested ScriptEngine (BepInEx.Debug) for developers.</summary>
    public static readonly PinnedDownload ScriptEngine = new("r11.2",
        "https://github.com/BepInEx/BepInEx.Debug/releases/download/r11.2/ScriptEngine_r11.2.zip",
        "6092e582b3f79c518a549503e5f13d65c5d74f0d6381366dd444e592cde13233");

    /// <summary>The newest stable BepInEx 5 version for Windows x64 on GitHub, shown for information.</summary>
    public static async Task<string> LatestAsync(HttpFetcher http, CancellationToken ct = default)
    {
        string json = await http.GetStringAsync(ReleasesUrl, ct).ConfigureAwait(false);
        using JsonDocument doc = JsonDocument.Parse(json);
        foreach (JsonElement release in doc.RootElement.EnumerateArray())
        {
            string? tag = ReleaseSources.Str(release, "tag_name");
            bool unstable = release.TryGetProperty("prerelease", out JsonElement pre) && pre.GetBoolean() ||
                            release.TryGetProperty("draft", out JsonElement draft) && draft.GetBoolean();
            if (unstable || tag == null || !tag.TrimStart('v', 'V').StartsWith("5."))
                continue;
            if (ReleaseSources.ZipAsset(release, WindowsX64Asset()) != null)
                return tag.TrimStart('v', 'V');
        }
        throw new InvalidOperationException("No BepInEx 5 release for Windows x64 was found on GitHub.");
    }

    /// <summary>Whether <paramref name="latest"/> is newer than the installed BepInEx.</summary>
    public static bool IsUpdate(BepInExStatus status, string? latest) =>
        status.Installed && VersionText.IsNewer(latest, status.Version);

    /// <summary>
    /// Extracts a BepInEx zip into the game folder. Existing config files are kept, and so is the
    /// loader's on/off setting in doorstop_config.ini.
    /// </summary>
    public static void InstallFromZip(string zipPath, GameInstall game, string stagingRoot)
    {
        bool? loaderWas = IsLoaderEnabled(game);
        string staging = Path.Combine(stagingRoot, "bepinex-" + Guid.NewGuid().ToString("N"));
        try
        {
            ZipInstaller.ExtractSafely(zipPath, staging);
            if (!File.Exists(Path.Combine(staging, "winhttp.dll")) || !Directory.Exists(Path.Combine(staging, "BepInEx", "core")))
                throw new InstallException("This zip doesn't look like BepInEx 5 for Windows.");

            foreach (string file in Directory.EnumerateFiles(staging))
                File.Copy(file, Path.Combine(game.Root, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.EnumerateDirectories(staging))
            {
                string name = Path.GetFileName(dir);
                if (name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (string sub in Directory.EnumerateDirectories(dir))
                    {
                        bool isConfig = Path.GetFileName(sub).Equals("config", StringComparison.OrdinalIgnoreCase);
                        FileOps.CopyDirectory(sub, Path.Combine(game.BepInEx, Path.GetFileName(sub)), overwrite: !isConfig);
                    }
                    foreach (string file in Directory.EnumerateFiles(dir))
                        File.Copy(file, Path.Combine(game.BepInEx, Path.GetFileName(file)), overwrite: true);
                }
                else
                {
                    FileOps.CopyDirectory(dir, Path.Combine(game.Root, name));
                }
            }
            Directory.CreateDirectory(game.Plugins);
            if (loaderWas == false && IsLoaderEnabled(game) == true)
                SetLoaderEnabled(game, false);
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }
}
