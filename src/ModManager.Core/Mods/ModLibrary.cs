using ModManager.Core.Game;

namespace ModManager.Core.Mods;

/// <summary>The mods in a game folder, and the file moves that enable and disable them.</summary>
public sealed class ModLibrary
{
    private readonly GameInstall _game;

    public IReadOnlyList<ModUnit> Units { get; private set; } = [];

    public ModLibrary(GameInstall game) => _game = game;

    public IReadOnlyList<ModUnit> Refresh()
    {
        var units = new List<ModUnit>();
        units.AddRange(ScanFolder(_game.Plugins, ModState.Enabled));
        units.AddRange(ScanFolder(_game.DisabledPlugins, ModState.Disabled));
        units.AddRange(ScanFolder(_game.Scripts, ModState.DevScript));
        FindProblems(units);
        Units = units.OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return Units;
    }

    public ModUnit? FindByGuid(string guid) =>
        Units.FirstOrDefault(u => u.State != ModState.DevScript && u.Guids.Contains(guid, StringComparer.OrdinalIgnoreCase));

    public void Enable(ModUnit unit) => Move(unit, ModState.Disabled, _game.Plugins);

    public void Disable(ModUnit unit) => Move(unit, ModState.Enabled, _game.DisabledPlugins);

    private static void Move(ModUnit unit, ModState expected, string targetFolder)
    {
        if (unit.State != expected)
            throw new InvalidOperationException($"{unit.Name} is {unit.State}, not {expected}.");
        Directory.CreateDirectory(targetFolder);
        string target = Path.Combine(targetFolder, unit.EntryName);
        if (Directory.Exists(target) || File.Exists(target))
            throw new IOException($"{target} already exists. Remove one of the two copies of {unit.Name} first.");
        if (unit.IsFolder)
            Directory.Move(unit.Path, target);
        else
            File.Move(unit.Path, target);
    }

    /// <summary>Reads one mod folder or loose DLL anywhere on disk.</summary>
    public static ModUnit ReadEntry(string path, ModState state) => Directory.Exists(path)
        ? new ModUnit(path, isFolder: true, state, Directory.EnumerateFiles(path, "*.dll", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).SelectMany(PluginInspector.Read).ToList())
        : new ModUnit(path, isFolder: false, state, PluginInspector.Read(path));

    internal static IEnumerable<ModUnit> ScanFolder(string folder, ModState state)
    {
        if (!Directory.Exists(folder))
            yield break;

        foreach (string dir in Directory.EnumerateDirectories(folder).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            List<PluginInfo> plugins = Directory.EnumerateFiles(dir, "*.dll", SearchOption.AllDirectories)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .SelectMany(PluginInspector.Read)
                .ToList();
            yield return new ModUnit(dir, isFolder: true, state, plugins);
        }

        foreach (string dll in Directory.EnumerateFiles(folder, "*.dll").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            yield return new ModUnit(dll, isFolder: false, state, PluginInspector.Read(dll));
    }

    internal static void FindProblems(List<ModUnit> units)
    {
        List<ModUnit> active = units.Where(u => u.State != ModState.Disabled).ToList();
        var activeGuids = active.SelectMany(u => u.Plugins)
            .GroupBy(p => p.Guid, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var installedGuids = units.SelectMany(u => u.Plugins).Select(p => p.Guid).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (ModUnit unit in units)
        {
            if (unit.State != ModState.Disabled)
            {
                foreach (PluginInfo plugin in unit.Plugins)
                {
                    if (activeGuids.TryGetValue(plugin.Guid, out var copies) && copies.Count > 1)
                        unit.Problems.Add($"{plugin.Name} is installed more than once; BepInEx loads only one copy.");

                    foreach (PluginDependency dep in plugin.Dependencies.Where(d => !d.Soft))
                    {
                        if (!activeGuids.ContainsKey(dep.Guid) && !installedGuids.Contains(dep.Guid))
                            unit.MissingGuids.Add(dep.Guid);
                        if (!activeGuids.ContainsKey(dep.Guid))
                            unit.Problems.Add($"Needs {dep.Guid}{(dep.MinVersion != null ? $" {dep.MinVersion} or newer" : "")}, which isn't installed or is disabled.");
                    }
                }
            }

            if (unit.Plugins.Count > 0 && unit.Plugins.All(p => p.Processes.Count > 0 &&
                    !p.Processes.Any(proc => proc.Equals(GameInstall.ExeName, StringComparison.OrdinalIgnoreCase))))
                unit.Problems.Add("Made for a different game: BepInEx won't load it here.");

            if (unit.Plugins.Count == 0 && unit.State != ModState.DevScript)
                unit.Problems.Add("No BepInEx plugin found inside (it may be a library another mod uses).");
        }

        foreach (ModUnit unit in units)
        {
            List<string> distinct = unit.Problems.Distinct().ToList();
            unit.Problems.Clear();
            unit.Problems.AddRange(distinct);
        }
    }
}
