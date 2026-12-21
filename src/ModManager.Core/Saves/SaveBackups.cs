using System.IO.Compression;
using System.Text.Json;

namespace ModManager.Core.Saves;

/// <summary>One backup zip and what it holds.</summary>
public sealed record SaveBackup(string Path, DateTime Created, string Scope, string Reason, bool Automatic, long Bytes, string? Fingerprint = null)
{
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// Zips of the saves folder (all schools, or one), kept in the manager's own folder.
/// Each zip holds paths relative to the saves folder and a backup.json describing it.
/// </summary>
public sealed class SaveBackups
{
    private const string InfoEntry = "backup.json";
    public const string AllSchools = "All schools";
    private readonly string _folder;

    public SaveBackups(string folder) => _folder = folder;

    public string Folder => _folder;

    /// <summary>Zips every school (school == null) or one school's folder. Returns null when there is nothing to back up.</summary>
    public SaveBackup? Create(string savesRoot, School? school, string reason, bool automatic, DateTime? now = null)
    {
        IReadOnlyList<School> schools = school != null ? [school] : SaveLibrary.Schools(savesRoot);
        if (schools.Count == 0)
            return null;
        DateTime time = now ?? DateTime.Now;
        string scope = school?.Name ?? AllSchools;
        Directory.CreateDirectory(_folder);
        string name = $"{time:yyyy-MM-dd HH-mm-ss} {Safe(scope)}{(automatic ? " (auto)" : "")}.zip";
        string path = System.IO.Path.Combine(_folder, name);
        string temp = path + ".tmp";
        using (ZipArchive zip = ZipFile.Open(temp, ZipArchiveMode.Create))
        {
            foreach (School s in schools)
                foreach (SaveFile save in s.Saves)
                {
                    string relative = System.IO.Path.GetRelativePath(savesRoot, save.Path).Replace('\\', '/');
                    using FileStream source = new(save.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    ZipArchiveEntry entry = zip.CreateEntry(relative, CompressionLevel.Optimal);
                    entry.LastWriteTime = save.Modified;
                    using Stream target = entry.Open();
                    source.CopyTo(target);
                }
            ZipArchiveEntry info = zip.CreateEntry(InfoEntry);
            using Stream infoStream = info.Open();
            JsonSerializer.Serialize(infoStream, new Info(time, scope, reason, automatic, SaveLibrary.Fingerprint(schools)));
        }
        File.Move(temp, path, overwrite: true);
        return Read(path);
    }

    /// <summary>Every backup, newest first.</summary>
    public IReadOnlyList<SaveBackup> List()
    {
        if (!Directory.Exists(_folder))
            return [];
        return Directory.EnumerateFiles(_folder, "*.zip").Select(Read).OfType<SaveBackup>()
            .OrderByDescending(b => b.Created).ToList();
    }

    /// <summary>
    /// Writes a backup's saves back into the saves folder, replacing files with the same name.
    /// Saves made since the backup that it doesn't hold are left alone.
    /// </summary>
    public int Restore(SaveBackup backup, string savesRoot)
    {
        string root = System.IO.Path.GetFullPath(savesRoot);
        int count = 0;
        using ZipArchive zip = ZipFile.OpenRead(backup.Path);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            if (entry.FullName == InfoEntry || string.IsNullOrEmpty(entry.Name))
                continue;
            string target = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, entry.FullName));
            if (!target.StartsWith(root + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                continue;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
            count++;
        }
        return count;
    }

    public void Delete(SaveBackup backup) => File.Delete(backup.Path);

    /// <summary>Keeps the newest <paramref name="keep"/> automatic backups; manual ones are never removed.</summary>
    public void PruneAutomatic(int keep)
    {
        foreach (SaveBackup old in List().Where(b => b.Automatic).Skip(keep))
            File.Delete(old.Path);
    }

    /// <summary>True when the newest backup of all schools holds exactly the saves there are now.</summary>
    public bool IsUpToDate(string savesRoot) =>
        List().FirstOrDefault(b => b.Scope == AllSchools) is { Fingerprint: { } f } && f == SaveLibrary.Fingerprint(SaveLibrary.Schools(savesRoot));

    /// <summary>Space all backups use, in bytes.</summary>
    public long TotalBytes() => List().Sum(b => b.Bytes);

    /// <summary>When the newest automatic backup was made, or null.</summary>
    public DateTime? LastAutomatic() => List().FirstOrDefault(b => b.Automatic)?.Created;

    private static SaveBackup? Read(string path)
    {
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(path);
            ZipArchiveEntry? entry = zip.GetEntry(InfoEntry);
            if (entry == null)
                return null;
            using Stream s = entry.Open();
            Info? info = JsonSerializer.Deserialize<Info>(s);
            return info == null ? null : new SaveBackup(path, info.Created, info.Scope, info.Reason, info.Automatic, new FileInfo(path).Length, info.Fingerprint);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Safe(string text) =>
        string.Concat(text.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();

    private sealed record Info(DateTime Created, string Scope, string Reason, bool Automatic, string? Fingerprint = null);
}
