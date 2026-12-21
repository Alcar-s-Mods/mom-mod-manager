namespace ModManager.Core;

/// <summary>Where the manager keeps its own files. Nothing of the manager's goes into the game folder.</summary>
public sealed class AppPaths
{
    public string Root { get; }
    public string SettingsFile => Path.Combine(Root, "settings.json");
    public string Backups => Path.Combine(Root, "backups");
    public string Downloads => Path.Combine(Root, "downloads");
    public string HttpCache => Path.Combine(Root, "http-cache.json");
    public string Staging => Path.Combine(Root, "staging");
    public string Profiles => Path.Combine(Root, "profiles");
    public string SaveBackups => Path.Combine(Root, "save-backups");
    public string PatcherBackups => Path.Combine(Root, "patcher-backups");

    public AppPaths(string root)
    {
        Root = root;
        Directory.CreateDirectory(Root);
    }

    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Alcar", "MindOverMagicModManager");

    /// <summary>The manager's folder; a named profile (test builds only) gets a folder of its own beside it.</summary>
    public static AppPaths Default(string? profile = null) => new(profile == null ? DefaultRoot : $"{DefaultRoot}-{profile}");
}
