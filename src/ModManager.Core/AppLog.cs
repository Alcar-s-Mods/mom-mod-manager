namespace ModManager.Core;

/// <summary>The manager's own log (manager.log in its folder), rolled over to manager.old.log past 1 MB.</summary>
public static class AppLog
{
    public const long MaxBytes = 1024 * 1024;
    private static readonly object Gate = new();
    private static string? _file;

    public static string? File => _file;
    public static string? OldFile => _file == null ? null : Path.ChangeExtension(_file, ".old.log");

    public static void Start(string folder)
    {
        _file = Path.Combine(folder, "manager.log");
        Write("Info", "Mod Manager started.");
    }

    public static void Info(string message) => Write("Info", message);

    public static void Warning(string message) => Write("Warning", message);

    public static void Error(string message, Exception? exception = null) =>
        Write("Error", exception == null ? message : $"{message}\n{exception}");

    /// <summary>The newest warning and error entries, oldest first.</summary>
    public static IReadOnlyList<string> RecentProblems(int max)
    {
        lock (Gate)
        {
            if (_file == null || !System.IO.File.Exists(_file))
                return [];
            try
            {
                return Entries(System.IO.File.ReadAllLines(_file))
                    .Where(e => e.StartsWith('[') && (e.Contains("] Warning:") || e.Contains("] Error:")))
                    .TakeLast(max).ToList();
            }
            catch (IOException) { return []; }
        }
    }

    private static IEnumerable<string> Entries(string[] lines)
    {
        string? current = null;
        foreach (string line in lines)
        {
            if (line.StartsWith('[') && current != null)
            {
                yield return current;
                current = line;
            }
            else
            {
                current = current == null ? line : current + "\n" + line;
            }
        }
        if (current != null)
            yield return current;
    }

    private static void Write(string level, string message)
    {
        lock (Gate)
        {
            if (_file == null)
                return;
            try
            {
                var info = new FileInfo(_file);
                if (info.Exists && info.Length > MaxBytes)
                    System.IO.File.Move(_file, OldFile!, overwrite: true);
                System.IO.File.AppendAllText(_file, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {level}: {message}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
