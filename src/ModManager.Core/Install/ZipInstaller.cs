using System.IO.Compression;
using System.Text.Json;
using ModManager.Core.Game;
using ModManager.Core.Mods;

namespace ModManager.Core.Install;

public sealed class InstallException(string message) : Exception(message);

/// <summary>What an install did: the units now in the game folder and the old versions it backed up.</summary>
public sealed record InstallResult(IReadOnlyList<string> Installed, IReadOnlyList<BackupInfo> Replaced);

/// <summary>
/// Installs a mod zip. Accepted layouts, after any single wrapping folder:
/// <list type="bullet">
/// <item>a BepInEx folder (BepInEx\plugins, \config, \patchers are used, nothing else);</item>
/// <item>plugins (and optional config, patchers) folders, as in Thunderstore packages;</item>
/// <item>one folder of DLLs, which becomes plugins\&lt;folder&gt;;</item>
/// <item>loose DLLs, which go into plugins\&lt;mod name&gt;.</item>
/// </list>
/// An older copy of the same mod (matched by plugin GUID) is backed up and replaced, keeping
/// its enabled or disabled state. Existing config files are never overwritten.
/// </summary>
public sealed class ZipInstaller
{
    private static readonly string[] DocFiles = [".md", ".txt", ".png", ".jpg", ".json", ".url"];

    private readonly GameInstall _game;
    private readonly AppPaths _paths;
    private readonly Backups _backups;

    public ZipInstaller(GameInstall game, AppPaths paths, Backups backups)
    {
        _game = game;
        _paths = paths;
        _backups = backups;
    }

    public InstallResult Install(string zipPath, ModLibrary library)
    {
        string staging = Path.Combine(_paths.Staging, Guid.NewGuid().ToString("N"));
        string wrapFolder = staging + "-wrap";
        try
        {
            ExtractSafely(zipPath, staging);
            Layout layout = Analyze(staging, Path.GetFileNameWithoutExtension(zipPath), wrapFolder);
            return Apply(layout, library);
        }
        finally
        {
            foreach (string temp in new[] { staging, wrapFolder })
                if (Directory.Exists(temp))
                    Directory.Delete(temp, recursive: true);
        }
    }

    /// <summary>Extracts the zip, refusing entries that would land outside the target folder.</summary>
    internal static void ExtractSafely(string zipPath, string target)
    {
        string root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            string relative = entry.FullName.Replace('\\', '/');
            string dest = Path.GetFullPath(Path.Combine(root, relative));
            if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InstallException($"The zip contains an unsafe path: {entry.FullName}");
            if (relative.EndsWith('/'))
            {
                Directory.CreateDirectory(dest);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            entry.ExtractToFile(dest, overwrite: true);
        }
    }

    /// <summary>Where each part of the staged files goes.</summary>
    internal sealed record Layout(
        IReadOnlyList<string> PluginEntries,   // folders or DLLs that go directly under plugins
        string? ConfigFolder,
        string? PatchersFolder);

    internal static Layout Analyze(string staging, string fallbackName, string wrapFolder)
    {
        string root = Unwrap(staging);

        if (File.Exists(Path.Combine(root, "winhttp.dll")) || Directory.Exists(Path.Combine(root, "BepInEx", "core")))
            throw new InstallException("This zip is BepInEx itself, not a mod. Use \"Install BepInEx\" instead.");

        string? bepinex = ChildDir(root, "BepInEx");
        string contentRoot = bepinex ?? root;
        string? plugins = ChildDir(contentRoot, "plugins");
        if (bepinex != null || plugins != null)
        {
            var entries = plugins == null ? new List<string>()
                : Directory.EnumerateFileSystemEntries(plugins).ToList();
            string? patchers = ChildDir(contentRoot, "patchers");
            if (entries.Count == 0 && patchers == null)
                throw new InstallException("The zip's plugins folder is empty.");
            return new Layout(entries, ChildDir(contentRoot, "config"), patchers);
        }

        // One folder of DLLs (plus any readme): that folder is the mod.
        List<string> dirs = Directory.EnumerateDirectories(root).ToList();
        bool onlyDocsBeside = Directory.EnumerateFiles(root).All(IsDoc);
        if (dirs.Count == 1 && onlyDocsBeside && ContainsDll(dirs[0]))
            return new Layout([dirs[0]], null, null);

        // Loose DLLs: wrap them in a folder named after the mod.
        if (!ContainsDll(root))
            throw new InstallException("No mod DLL was found in the zip.");
        string name = FileOps.SafeName(ThunderstoreName(root)
            ?? Directory.EnumerateFiles(root, "*.dll", SearchOption.AllDirectories).SelectMany(PluginInspector.Read).FirstOrDefault()?.Name
            ?? fallbackName);
        string wrapped = Path.Combine(wrapFolder, name);
        FileOps.CopyDirectory(root, wrapped);
        return new Layout([wrapped], null, null);
    }

    private InstallResult Apply(Layout layout, ModLibrary library)
    {
        library.Refresh();
        var installed = new List<string>();
        var replaced = new List<BackupInfo>();

        foreach (string entry in layout.PluginEntries)
        {
            List<string> guids = PluginsIn(entry).Select(p => p.Guid).ToList();
            bool enabled = true;
            foreach (ModUnit old in library.Units
                         .Where(u => u.State != ModState.DevScript && u.Guids.Intersect(guids, StringComparer.OrdinalIgnoreCase).Any())
                         .ToList())
            {
                enabled &= old.State == ModState.Enabled;
                replaced.Add(_backups.Take(old, Backups.Replaced));
            }

            string name = Path.GetFileName(entry);
            string target = Path.Combine(enabled ? _game.Plugins : _game.DisabledPlugins, name);
            if (Directory.Exists(target) || File.Exists(target))
            {
                // Same folder name with a different or no plugin GUID: backs up the existing folder too.
                ModUnit? clash = library.Units.FirstOrDefault(u => string.Equals(u.Path, target, StringComparison.OrdinalIgnoreCase));
                if (clash == null)
                    throw new InstallException($"{target} already exists.");
                replaced.Add(_backups.Take(clash, "Same folder name as a new install"));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (Directory.Exists(entry)) FileOps.CopyDirectory(entry, target);
            else File.Copy(entry, target);
            installed.Add(target);
        }

        if (layout.ConfigFolder != null)
            FileOps.CopyDirectory(layout.ConfigFolder, _game.Config, overwrite: false);
        if (layout.PatchersFolder != null)
            FileOps.CopyDirectory(layout.PatchersFolder, _game.Patchers);

        library.Refresh();
        return new InstallResult(installed, replaced);
    }

    private static IEnumerable<PluginInfo> PluginsIn(string entry) =>
        Directory.Exists(entry)
            ? Directory.EnumerateFiles(entry, "*.dll", SearchOption.AllDirectories).SelectMany(PluginInspector.Read)
            : PluginInspector.Read(entry);

    /// <summary>Steps into single wrapping folders (e.g. "MyMod-1.0\") that hold nothing else.</summary>
    private static string Unwrap(string folder)
    {
        while (true)
        {
            List<string> dirs = Directory.EnumerateDirectories(folder).ToList();
            if (dirs.Count != 1 || Directory.EnumerateFiles(folder).Any())
                return folder;
            string only = dirs[0];
            string name = Path.GetFileName(only);
            if (name.Equals("BepInEx", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("plugins", StringComparison.OrdinalIgnoreCase) ||
                Directory.EnumerateFiles(only, "*.dll").Any())
                return folder;
            folder = only;
        }
    }

    private static string? ChildDir(string folder, string name) =>
        Directory.EnumerateDirectories(folder).FirstOrDefault(d => Path.GetFileName(d).Equals(name, StringComparison.OrdinalIgnoreCase));

    private static bool ContainsDll(string folder) =>
        Directory.EnumerateFiles(folder, "*.dll", SearchOption.AllDirectories).Any();

    private static bool IsDoc(string file) =>
        DocFiles.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase) ||
        Path.GetFileName(file).StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase);

    private static string? ThunderstoreName(string folder)
    {
        string manifest = Path.Combine(folder, "manifest.json");
        if (!File.Exists(manifest))
            return null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifest));
            return doc.RootElement.TryGetProperty("name", out JsonElement n) ? n.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
