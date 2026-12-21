namespace ModManager.Core.Mods;

public enum ModState
{
    Enabled,
    Disabled,
    /// <summary>Loaded from BepInEx\scripts by ScriptEngine (a development build). Shown, not managed.</summary>
    DevScript,
    /// <summary>Removed from the game; a copy is kept with the manager's backups.</summary>
    Uninstalled,
}

/// <summary>
/// One installable unit: a folder directly under plugins (with everything in it), or a loose DLL
/// sitting directly in plugins. Enabling, disabling, updating and removing act on the whole unit.
/// </summary>
public sealed class ModUnit
{
    public string Path { get; }
    public bool IsFolder { get; }
    public ModState State { get; }
    public IReadOnlyList<PluginInfo> Plugins { get; }

    /// <summary>The folder or file name, unchanged when the unit moves between plugins and plugins-disabled.</summary>
    public string EntryName => System.IO.Path.GetFileName(Path);

    public PluginInfo? Main => Plugins.Count > 0 ? Plugins[0] : null;
    public string Name => Main?.Name ?? System.IO.Path.GetFileNameWithoutExtension(EntryName);
    public string Version => Main?.Version ?? "";
    public IEnumerable<string> Guids => Plugins.Select(p => p.Guid);

    /// <summary>Plugins only modders need: ScriptEngine and Alcar's own test tools.</summary>
    public static readonly IReadOnlySet<string> DevToolGuids =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "com.bepis.bepinex.scriptengine",
            "com.alcar.mom.devprofiler",
            "com.alcar.mom.autorunner",
        };

    /// <summary>A hot-reload build in BepInEx\scripts, or a developer tool such as ScriptEngine.</summary>
    public bool IsDevOnly => State == ModState.DevScript || Guids.Any(DevToolGuids.Contains);

    /// <summary>Filled in by <see cref="ModLibrary"/> once every unit is known.</summary>
    public List<string> Problems { get; } = [];

    /// <summary>Hard requirements that aren't installed at all (not just turned off).</summary>
    public List<string> MissingGuids { get; } = [];

    public ModUnit(string path, bool isFolder, ModState state, IReadOnlyList<PluginInfo> plugins)
    {
        Path = path;
        IsFolder = isFolder;
        State = state;
        Plugins = plugins;
    }

    public override string ToString() => $"{Name} {Version} ({State})";
}
