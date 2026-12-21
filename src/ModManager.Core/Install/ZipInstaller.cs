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

    /// <param name="expectedGuid">For downloads of a known mod: the zip must contain this plugin.</param>
    /// <param name="confirmOthers">For downloads of a known mod: asked, with their names, before other installed mods or patcher files are replaced.</param>
    public InstallResult Install(string zipPath, ModLibrary library, string? expectedGuid = null,
        Func<IReadOnlyList<string>, bool>? confirmOthers = null)
    {
        string staging = Path.Combine(_paths.Staging, Guid.NewGuid().ToString("N"));
        string wrapFolder = staging + "-wrap";
        try
        {
            ExtractSafely(zipPath, staging);
            Layout layout = Analyze(staging, Path.GetFileNameWithoutExtension(zipPath), wrapFolder);
            if (expectedGuid != null)
                CheckExpected(layout, library, expectedGuid, confirmOthers);
            return Apply(layout, library);
        }
        finally
        {
            foreach (string temp in new[] { staging, wrapFolder })
                if (Directory.Exists(temp))
                    Directory.Delete(temp, recursive: true);
        }
    }

    /// <summary>Saved copies of overwritten patcher files to keep, newest first.</summary>
    internal const int PatcherBackupsKept = 3;

    /// <summary>Most files and bytes a zip may unpack to.</summary>
    internal const int MaxEntries = 20000;
    internal const long MaxUnpackedBytes = 1L << 30;

    /// <summary>Extracts the zip, refusing entries that would land outside the target folder and zips that unpack too large.</summary>
    internal static void ExtractSafely(string zipPath, string target)
    {
        string root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        if (zip.Entries.Count > MaxEntries || zip.Entries.Sum(e => e.Length) > MaxUnpackedBytes)
            throw new InstallException("The zip unpacks to more than 1 GB or 20,000 files, so it wasn't installed.");
        long written = 0;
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
            using (Stream input = entry.Open())
            using (FileStream output = File.Create(dest))
            {
                byte[] buffer = new byte[81920];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    written += read;
                    if (written > MaxUnpackedBytes)
                        throw new InstallException("The zip unpacks to more than 1 GB, so it wasn't installed.");
                    output.Write(buffer, 0, read);
                }
            }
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

    /// <summary>
    /// Refuses a zip without <paramref name="expectedGuid"/>, and asks before it replaces any other installed mod
    /// (by plugin GUID or by folder name) or an existing patcher file.
    /// </summary>
    private void CheckExpected(Layout layout, ModLibrary library, string expectedGuid, Func<IReadOnlyList<string>, bool>? confirmOthers)
    {
        List<string> guids = layout.PluginEntries.SelectMany(PluginsIn).Select(p => p.Guid).ToList();
        if (!guids.Contains(expectedGuid, StringComparer.OrdinalIgnoreCase))
            throw new InstallException($"The download doesn't contain the mod it was meant to install ({expectedGuid}), so nothing was changed.");
        library.Refresh();
        var targets = new HashSet<string>(
            layout.PluginEntries.Select(Path.GetFileName).SelectMany(name => new[] { Path.Combine(_game.Plugins, name!), Path.Combine(_game.DisabledPlugins, name!) }),
            StringComparer.OrdinalIgnoreCase);
        var others = library.Units
            .Where(u => u.State != ModState.DevScript && !u.Guids.Contains(expectedGuid, StringComparer.OrdinalIgnoreCase) &&
                        (u.Guids.Intersect(guids, StringComparer.OrdinalIgnoreCase).Any() || targets.Contains(u.Path)))
            .Select(u => u.Name).ToList();
        if (layout.PatchersFolder != null)
            others.AddRange(PatchersReplaced(layout.PatchersFolder).Select(f => $"Patcher file {Path.GetRelativePath(_game.Patchers, f)}"));
        if (others.Count > 0 && confirmOthers?.Invoke(others) != true)
            throw new InstallException($"The download would also replace {string.Join(", ", others)}, so nothing was changed.");
    }

    /// <summary>Existing files in BepInEx\patchers that the zip's patchers folder would overwrite.</summary>
    private IEnumerable<string> PatchersReplaced(string patchersFolder) =>
        Directory.EnumerateFiles(patchersFolder, "*", SearchOption.AllDirectories)
            .Select(f => Path.Combine(_game.Patchers, Path.GetRelativePath(patchersFolder, f)))
            .Where(File.Exists);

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
        {
            List<string> overwritten = PatchersReplaced(layout.PatchersFolder).ToList();
            if (overwritten.Count > 0)
            {
                string backup = Path.Combine(_paths.PatcherBackups, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}");
                foreach (string file in overwritten)
                {
                    string dest = Path.Combine(backup, Path.GetRelativePath(_game.Patchers, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    File.Copy(file, dest);
                }
                foreach (string old in Directory.EnumerateDirectories(_paths.PatcherBackups).OrderDescending().Skip(PatcherBackupsKept))
                    Directory.Delete(old, recursive: true);
            }
            FileOps.CopyDirectory(layout.PatchersFolder, _game.Patchers);
        }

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
