using ModManager.Core.Catalog;

namespace ModManager.App.ViewModels;

/// <summary>A released mod in the "Get Mods" list.</summary>
public sealed class CatalogItem : ObservableObject
{
    private string? _installedVersion;

    public CatalogEntry Entry { get; }
    public CatalogItem(CatalogEntry entry) => Entry = entry;

    public string Name => Entry.Name;
    public string Description => Entry.Description;
    public string AuthorText => $"by {Entry.Author}";
    public bool HasNexus => Entry.NexusUrl != null;

    public string? InstalledVersion
    {
        get => _installedVersion;
        set
        {
            if (Set(ref _installedVersion, value))
            {
                Raise(nameof(IsInstalled));
                Raise(nameof(CanInstall));
                Raise(nameof(InstalledText));
                Raise(nameof(InstallTip));
            }
        }
    }

    public bool IsInstalled => InstalledVersion != null;
    /// <summary>Install is available only for mods that aren't installed.</summary>
    public bool CanInstall => !IsInstalled;
    public string InstallTip => IsInstalled ? "Already installed. Updates are on the Installed tab." : "Download and install the latest release";
    public string InstalledText => IsInstalled ? $"Installed, v{InstalledVersion}" : "";
}
