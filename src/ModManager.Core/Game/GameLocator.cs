namespace ModManager.Core.Game;

/// <summary>Finds the game in the Steam libraries.</summary>
public static class GameLocator
{
    /// <summary>
    /// Looks in every library listed by each Steam folder's libraryfolders.vdf (and the Steam
    /// folders themselves). Returns null when the game isn't found.
    /// </summary>
    public static GameInstall? Find(IEnumerable<string> steamFolders)
    {
        foreach (string library in Libraries(steamFolders))
        {
            string steamapps = Path.Combine(library, "steamapps");
            string manifest = Path.Combine(steamapps, $"appmanifest_{GameInstall.SteamAppId}.acf");
            string? installDir = null, buildId = null;
            if (File.Exists(manifest))
            {
                string text = File.ReadAllText(manifest);
                installDir = Vdf.Value(text, "installdir");
                buildId = Vdf.Value(text, "buildid");
            }

            string folder = Path.Combine(steamapps, "common", installDir ?? GameInstall.FolderName);
            if (GameInstall.LooksLikeGame(folder))
                return new GameInstall(folder, buildId);
        }
        return null;
    }

    /// <summary>Re-reads the Steam build number for a folder chosen by hand, if it sits in a Steam library.</summary>
    public static string? BuildIdFor(string gameFolder)
    {
        DirectoryInfo? common = Directory.GetParent(Path.GetFullPath(gameFolder).TrimEnd(Path.DirectorySeparatorChar));
        DirectoryInfo? steamapps = common?.Parent;
        if (steamapps == null)
            return null;
        string manifest = Path.Combine(steamapps.FullName, $"appmanifest_{GameInstall.SteamAppId}.acf");
        return File.Exists(manifest) ? Vdf.Value(File.ReadAllText(manifest), "buildid") : null;
    }

    internal static IEnumerable<string> Libraries(IEnumerable<string> steamFolders)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string steam in steamFolders)
        {
            if (!Directory.Exists(steam))
                continue;
            if (seen.Add(Path.GetFullPath(steam)))
                yield return steam;

            string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf))
                continue;
            foreach ((string key, string value) in Vdf.Pairs(File.ReadAllText(vdf)))
            {
                if (key.Equals("path", StringComparison.OrdinalIgnoreCase) && Directory.Exists(value) &&
                    seen.Add(Path.GetFullPath(value)))
                    yield return value;
            }
        }
    }
}
