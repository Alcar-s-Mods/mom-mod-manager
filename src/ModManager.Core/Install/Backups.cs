using System.Text.Json;
using ModManager.Core.Mods;

namespace ModManager.Core.Install;

/// <summary>What a backup holds, saved beside it as backup.json.</summary>
public sealed record BackupInfo(string EntryName, string Name, string Version, string[] Guids, bool WasEnabled, string Reason, DateTime TakenUtc)
{
    public string Folder { get; init; } = "";
}

/// <summary>
/// Old versions kept when a mod is updated or removed, for roll back and restore.
/// Each backup is a folder: backup.json plus the mod's folder or DLL under "content".
/// </summary>
public sealed class Backups
{
    public const string Uninstalled = "Uninstalled";
    public const string Replaced = "Replaced by an install";
    public const string RolledBack = "Rolled back";

    private const string InfoFile = "backup.json";
    private const string ContentFolder = "content";
    private readonly string _root;

    public Backups(string root) => _root = root;

    /// <summary>Moves the unit out of the game folder into a new backup.</summary>
    public BackupInfo Take(ModUnit unit, string reason)
    {
        string folder = Path.Combine(_root, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{FileOps.SafeName(unit.EntryName)}");
        var info = new BackupInfo(unit.EntryName, unit.Name, unit.Version, unit.Guids.ToArray(),
            unit.State == ModState.Enabled, reason, DateTime.UtcNow) { Folder = folder };
        FileOps.MoveEntry(unit.Path, Path.Combine(folder, ContentFolder, unit.EntryName));
        File.WriteAllText(Path.Combine(folder, InfoFile), JsonSerializer.Serialize(info));
        return info;
    }

    public IReadOnlyList<BackupInfo> All()
    {
        if (!Directory.Exists(_root))
            return [];
        var list = new List<BackupInfo>();
        foreach (string dir in Directory.EnumerateDirectories(_root))
        {
            try
            {
                var info = JsonSerializer.Deserialize<BackupInfo>(File.ReadAllText(Path.Combine(dir, InfoFile)));
                if (info != null && Directory.Exists(Path.Combine(dir, ContentFolder)))
                    list.Add(info with { Folder = dir });
            }
            catch (Exception e) when (e is IOException or JsonException) { }
        }
        return list.OrderByDescending(b => b.TakenUtc).ToList();
    }

    public IReadOnlyList<BackupInfo> For(IEnumerable<string> guids)
    {
        var set = new HashSet<string>(guids, StringComparer.OrdinalIgnoreCase);
        return All().Where(b => b.Guids.Any(set.Contains)).ToList();
    }

    /// <summary>Puts a backup back into plugins (or plugins-disabled), then forgets it.</summary>
    public string Restore(BackupInfo backup, string pluginsFolder, string disabledFolder)
    {
        string target = Path.Combine(backup.WasEnabled ? pluginsFolder : disabledFolder, backup.EntryName);
        if (Directory.Exists(target) || File.Exists(target))
            throw new IOException($"{target} already exists.");
        FileOps.MoveEntry(Path.Combine(backup.Folder, ContentFolder, backup.EntryName), target);
        Directory.Delete(backup.Folder, recursive: true);
        return target;
    }

    /// <summary>Keeps the newest <paramref name="keep"/> backups of each mod; 0 removes them all.</summary>
    public void Prune(int keep)
    {
        foreach (var group in All().GroupBy(b => b.Guids.FirstOrDefault() ?? b.EntryName, StringComparer.OrdinalIgnoreCase))
            foreach (BackupInfo old in group.Skip(Math.Max(keep, 0)))
                Directory.Delete(old.Folder, recursive: true);
    }

    /// <summary>The mod folder or DLL inside a backup.</summary>
    public static string ContentPath(BackupInfo backup) => Path.Combine(backup.Folder, ContentFolder, backup.EntryName);

    /// <summary>Deletes one backup for good.</summary>
    public void Delete(BackupInfo backup) => Directory.Delete(backup.Folder, recursive: true);

    /// <summary>Deletes every backup for good.</summary>
    public void DeleteAll()
    {
        foreach (BackupInfo b in All())
            Directory.Delete(b.Folder, recursive: true);
    }

    /// <summary>Space one backup uses, in bytes.</summary>
    public static long Size(BackupInfo backup)
    {
        try
        {
            return Directory.EnumerateFiles(backup.Folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
