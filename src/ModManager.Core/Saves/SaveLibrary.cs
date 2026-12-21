using System.Text.RegularExpressions;

namespace ModManager.Core.Saves;

/// <summary>One .sav file.</summary>
public sealed record SaveFile(string Name, string Path, DateTime Modified, long Bytes);

/// <summary>One school: a folder "&lt;School name&gt; &lt;guid&gt;" holding its saves.</summary>
public sealed record School(string Name, string Folder, IReadOnlyList<SaveFile> Saves)
{
    public DateTime LastPlayed => Saves.Count == 0 ? DateTime.MinValue : Saves.Max(s => s.Modified);
    public long Bytes => Saves.Sum(s => s.Bytes);
}

/// <summary>
/// Reads the game's saves folder: saves\&lt;account id&gt;\&lt;School name&gt; &lt;guid&gt;\*.sav.
/// </summary>
public static partial class SaveLibrary
{
    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Sparkypants", "Mind Over Magic", "saves");

    /// <summary>Every school with at least one save, most recently played first.</summary>
    public static IReadOnlyList<School> Schools(string root)
    {
        if (!Directory.Exists(root))
            return [];
        var schools = new List<School>();
        try
        {
            foreach (string account in Directory.EnumerateDirectories(root))
                foreach (string folder in Directory.EnumerateDirectories(account))
                {
                    List<SaveFile> saves = Directory.EnumerateFiles(folder, "*.sav")
                        .Select(f => new FileInfo(f))
                        .Select(f => new SaveFile(System.IO.Path.GetFileNameWithoutExtension(f.Name), f.FullName, f.LastWriteTime, f.Length))
                        .OrderByDescending(s => s.Modified)
                        .ToList();
                    if (saves.Count > 0)
                        schools.Add(new School(SchoolName(System.IO.Path.GetFileName(folder)), folder, saves));
                }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return schools.OrderByDescending(s => s.LastPlayed).ToList();
    }

    /// <summary>A value that changes when any save is added, removed or rewritten.</summary>
    public static string Fingerprint(IEnumerable<School> schools)
    {
        var text = new System.Text.StringBuilder();
        foreach (SaveFile s in schools.SelectMany(s => s.Saves).OrderBy(s => s.Path, StringComparer.OrdinalIgnoreCase))
            text.Append(s.Path).Append('|').Append(s.Bytes).Append('|').Append(s.Modified.Ticks).Append('\n');
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>The folder name without its trailing guid.</summary>
    public static string SchoolName(string folderName) => GuidSuffix().Replace(folderName, "").Trim() is { Length: > 0 } n ? n : folderName;

    [GeneratedRegex(@"\s+[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$")]
    private static partial Regex GuidSuffix();
}
