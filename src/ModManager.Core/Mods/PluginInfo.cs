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
}
