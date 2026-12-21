namespace ModManager.Core.Catalog;

/// <summary>
/// A released mod the manager can install in one click from its GitHub release.
/// A pinned entry names the reviewed release (<paramref name="Tag"/>) and its zip's SHA-256; only that release is installed.
/// </summary>
public sealed record CatalogEntry(string Guid, string Name, string Author, string Description, string GitHubUrl, string? NexusUrl,
    string? Tag = null, string? Sha256 = null)
{
    public bool IsPinned => Tag != null && Sha256 != null;
}

/// <summary>
/// Built-in fallback for the one-click list (the live list is <see cref="CatalogSource"/>).
/// Only released mods belong here. Keep it in step with docs/catalog.json.
/// </summary>
public static class ModCatalog
{
    public static readonly IReadOnlyList<CatalogEntry> Entries =
    [
        new("com.alcar.mom.emergencytaskpriority", "Emergency Task Priority", "Alcar",
            "Adds Emergency (!!) to Task Priority, so any task can be rushed without waking sleeping mages.",
            "https://github.com/Alcar-s-Mods/mom-emergency-task-priority", "https://www.nexusmods.com/mindovermagic/mods/11"),
        new("com.alcar.mom.modmenu", "Mod Menu", "Alcar",
            "Change any mod's settings in game, from a new Mods tab in the game's Settings window.",
            "https://github.com/Alcar-s-Mods/mom-mod-menu", "https://www.nexusmods.com/mindovermagic/mods/8"),
        new("com.alcar.mom.schedulefix", "Schedule Fix", "Alcar",
            "Mages stay near home during Sleep, Eating and Recreation instead of running off to do chores.",
            "https://github.com/Alcar-s-Mods/mom-schedule-fix", "https://www.nexusmods.com/mindovermagic/mods/9"),
        new("com.alcar.mom.storagemanager", "Storage Manager", "Alcar",
            "Name your chests, spot full or overallocated ones, and manage all storage from one window.",
            "https://github.com/Alcar-s-Mods/mom-storage-manager", "https://www.nexusmods.com/mindovermagic/mods/10"),
    ];

    /// <summary>The GitHub owner whose list entries may follow their latest release without a pin.</summary>
    public const string TrustedOwner = "Alcar-s-Mods";

    /// <summary>The game's Nexus Mods page, where many mods beyond this list are shared.</summary>
    public const string NexusGamePage = "https://www.nexusmods.com/mindovermagic/mods";

    /// <summary>The list in use: the online one once loaded, otherwise the built-in one.</summary>
    public static IReadOnlyList<CatalogEntry> Current { get; set; } = Entries;

    public static CatalogEntry? FindByGuid(string guid) =>
        Current.FirstOrDefault(e => e.Guid.Equals(guid, StringComparison.OrdinalIgnoreCase)) ??
        Entries.FirstOrDefault(e => e.Guid.Equals(guid, StringComparison.OrdinalIgnoreCase));
}
