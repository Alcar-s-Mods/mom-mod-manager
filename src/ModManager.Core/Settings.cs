using System.Text.Json;

namespace ModManager.Core;

public sealed class Settings
{
    /// <summary>Chosen by hand, or remembered after it was found in Steam.</summary>
    public string? GameFolder { get; set; }

    /// <summary>Check GitHub for mod updates when the manager opens.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>
    /// Shows development builds loaded from BepInEx\scripts (hot reload) and developer tools.
    /// Off by default. Toggled with Ctrl+Shift+D.
    /// </summary>
    public bool DevMode { get; set; }

    /// <summary>The Getting started guide was hidden by the player.</summary>
    public bool GuideHidden { get; set; }

    /// <summary>The game's Steam build when the manager last ran, to notice game updates.</summary>
    public string? LastBuildId { get; set; }

    /// <summary>How many old versions to keep per mod for rollback.</summary>
    public int BackupsPerMod { get; set; } = 3;

    /// <summary>Keep older versions of mods for Roll back and undoing an uninstall.</summary>
    public bool KeepModBackups { get; set; } = true;

    /// <summary>Back up every save before installing or updating mods (at most once an hour).</summary>
    public bool BackupSavesBeforeChanges { get; set; } = true;

    /// <summary>How many automatic save backups to keep. Manual backups are kept until deleted.</summary>
    public int AutomaticSaveBackups { get; set; } = 5;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load(AppPaths paths)
    {
        try
        {
            if (File.Exists(paths.SettingsFile))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(paths.SettingsFile)) ?? new Settings();
        }
        catch (JsonException) { }
        return new Settings();
    }

    public void Save(AppPaths paths) => File.WriteAllText(paths.SettingsFile, JsonSerializer.Serialize(this, Json));
}
