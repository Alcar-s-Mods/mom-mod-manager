namespace ModManager.Core.Game;

/// <summary>The game folder and the BepInEx folders inside it.</summary>
public sealed class GameInstall
{
    public const int SteamAppId = 1270580;
    public const string FolderName = "MindOverMagic";
    public const string ExeName = "mindovermagic.exe";
    public const string ProcessName = "mindovermagic";
    public const string DataFolderName = "mindovermagic_Data";

    public string Root { get; }
    public string BepInEx => Path.Combine(Root, "BepInEx");
    public string Plugins => Path.Combine(BepInEx, "plugins");

    /// <summary>Disabled mods live here, outside the plugins folder.</summary>
    public string DisabledPlugins => Path.Combine(BepInEx, "plugins-disabled");

    /// <summary>ScriptEngine's hot-reload folder (development builds).</summary>
    public string Scripts => Path.Combine(BepInEx, "scripts");

    public string Config => Path.Combine(BepInEx, "config");
    public string Patchers => Path.Combine(BepInEx, "patchers");
    public string LogFile => Path.Combine(BepInEx, "LogOutput.log");

    /// <summary>Steam build number from the app manifest, when the game was found through Steam.</summary>
    public string? SteamBuildId { get; }

    public GameInstall(string root, string? steamBuildId = null)
    {
        Root = Path.GetFullPath(root);
        SteamBuildId = steamBuildId;
    }

    /// <summary>True when the folder holds the game (its exe or its data folder).</summary>
    public static bool LooksLikeGame(string folder) =>
        File.Exists(Path.Combine(folder, ExeName)) || Directory.Exists(Path.Combine(folder, DataFolderName));
}
