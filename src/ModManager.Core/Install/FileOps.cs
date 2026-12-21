namespace ModManager.Core.Install;

internal static class FileOps
{
    /// <summary>Copies a folder tree. With <paramref name="overwrite"/> false, files already there are kept.</summary>
    public static void CopyDirectory(string source, string target, bool overwrite = true)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            string dest = Path.Combine(target, Path.GetFileName(file));
            if (overwrite || !File.Exists(dest))
                File.Copy(file, dest, overwrite);
        }
        foreach (string dir in Directory.EnumerateDirectories(source))
            CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)), overwrite);
    }

    /// <summary>Moves a file or folder; across drives, copies and then deletes.</summary>
    public static void MoveEntry(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        bool isDir = Directory.Exists(source);
        try
        {
            if (isDir) Directory.Move(source, target);
            else File.Move(source, target);
        }
        catch (IOException) when (isDir && !SameRoot(source, target))
        {
            CopyDirectory(source, target);
            Directory.Delete(source, recursive: true);
        }
    }

    private static bool SameRoot(string a, string b) =>
        string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    /// <summary>A safe single folder name made from a mod name.</summary>
    public static string SafeName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToArray();
        string cleaned = new string(name.Where(c => !invalid.Contains(c)).ToArray()).Trim().Trim('.');
        return string.IsNullOrEmpty(cleaned) ? "Mod" : cleaned;
    }
}
