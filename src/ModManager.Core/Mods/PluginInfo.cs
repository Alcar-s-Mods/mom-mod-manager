namespace ModManager.Core.Mods;

/// <summary>A BepInEx plugin dependency: [BepInDependency(guid, ...)].</summary>
public sealed record PluginDependency(string Guid, bool Soft, string? MinVersion);

/// <summary>What one plugin class declares, read from its DLL without loading it.</summary>
public sealed record PluginInfo(
    string Guid,
    string Name,
    string Version,
    string DllPath,
    IReadOnlyList<PluginDependency> Dependencies,
    IReadOnlyList<string> Processes,
    IReadOnlyDictionary<string, string> Metadata)
{
    public const string UpdateUrlKey = "ModMenu.UpdateUrl";
    public const string NexusUrlKey = "ModMenu.NexusUrl";

    public string? UpdateUrl => Metadata.GetValueOrDefault(UpdateUrlKey);
    public string? NexusUrl => Metadata.GetValueOrDefault(NexusUrlKey);

    /// <summary>The plugin's settings file name, or null when its GUID can't name a file inside the config folder.</summary>
    public string? ConfigFileName => ConfigNames.IsPlain(Guid + ".cfg") ? Guid + ".cfg" : null;
}

/// <summary>Settings file names that stay inside BepInEx\config.</summary>
public static class ConfigNames
{
    private static readonly char[] Separators = ['\\', '/', ':'];

    public static bool IsPlain(string name) =>
        name.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) && name == Path.GetFileName(name) &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.IndexOfAny(Separators) < 0 &&
        !name.StartsWith('.') && !name.Contains("..");
}
