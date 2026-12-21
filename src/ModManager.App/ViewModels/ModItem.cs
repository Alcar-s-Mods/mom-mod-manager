using ModManager.Core.Install;
using ModManager.Core.Mods;
using ModManager.Core.Updates;

namespace ModManager.App.ViewModels;

/// <summary>One row in the Installed list and the details shown when it is selected.</summary>
public sealed class ModItem : ObservableObject
{
    private readonly Func<ModItem, bool, Task> _toggle;
    private AvailableUpdate? _update;
    private IReadOnlyList<BackupInfo> _backups = [];

    public ModUnit Unit { get; }

    public ModItem(ModUnit unit, Func<ModItem, bool, Task> toggle)
    {
        Unit = unit;
        _toggle = toggle;
    }

    public string Name => Unit.Name;
    public string Version => Unit.Version.Length > 0 ? "v" + Unit.Version : "";
    public string Guid => Unit.Main?.Guid ?? "(no plugin)";
    public string Location => Unit.Path;
    public bool IsDev => Unit.IsDevOnly;
    public bool CanToggle => Unit.State is ModState.Enabled or ModState.Disabled;
    public bool IsUninstalled => Unit.State == ModState.Uninstalled;

    /// <summary>For an uninstalled mod: the copy that Restore puts back.</summary>
    public BackupInfo? KeptCopy { get; init; }

    /// <summary>Updated since the manager was opened; Roll back updates returns it to the version before.</summary>
    public bool UpdatedThisSession { get; init; }

    /// <summary>A required mod that isn't installed but is on the one-click list.</summary>
    public CatalogItem? MissingInstall { get; init; }
    public bool HasMissingInstall => MissingInstall != null;
    public string MissingInstallLabel => MissingInstall == null ? "" : $"Install {MissingInstall.Name}";

    /// <summary>Release notes of the installed version when the manager installed it in the last two weeks.</summary>
    public string? RecentNotes { get; init; }
    public bool HasRecentNotes => RecentNotes != null && !HasUpdate;
    public string RecentNotesTitle => $"What's new in {Version}";

    /// <summary>The GitHub releases page, for every version's notes.</summary>
    public string? ReleasesUrl =>
        new[] { ReleaseSources.HttpsOrNull(Unit.Main?.UpdateUrl), PageUrl }
            .Where(u => u != null && u.Contains("github.com", StringComparison.OrdinalIgnoreCase))
            .Select(u => GitHubReleases(u!)).FirstOrDefault(u => u != null);

    private static string? GitHubReleases(string url)
    {
        var m = System.Text.RegularExpressions.Regex.Match(url, @"github\.com/(?:repos/)?([^/]+)/([^/?#]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success ? $"https://github.com/{m.Groups[1].Value}/{m.Groups[2].Value}/releases" : null;
    }

    public string StateText => Unit.State switch
    {
        ModState.Enabled => "Enabled",
        ModState.Disabled => "Disabled",
        ModState.Uninstalled => "Uninstalled. A copy is kept: click Restore to put it back.",
        _ => "Development build (BepInEx\\scripts, hot reload)",
    };

    public string VersionLine => Version.Length > 0 ? $"{Version}  ·  {StateText}" : StateText;

    /// <summary>Bound two-way to the switch; changing it moves the files.</summary>
    public bool IsEnabled
    {
        get => Unit.State is ModState.Enabled or ModState.DevScript;
        set
        {
            if (value != IsEnabled)
                _ = _toggle(this, value);
        }
    }

    public IReadOnlyList<string> Problems => Unit.Problems;
    public bool HasProblems => Unit.Problems.Count > 0;

    public IEnumerable<string> PluginLines => Unit.Plugins.Skip(1).Select(p => $"{p.Name} {p.Version} ({p.Guid})");
    public bool HasMorePlugins => Unit.Plugins.Count > 1;

    public string? PageUrl => Update?.Release.PageUrl ?? ReleaseSources.HttpsOrNull(Unit.Main?.UpdateUrl)
        ?? Core.Catalog.ModCatalog.FindByGuid(Guid)?.GitHubUrl;
    public string? NexusUrl => Update?.Release.NexusUrl ?? ReleaseSources.HttpsOrNull(Unit.Main?.NexusUrl)
        ?? Core.Catalog.ModCatalog.FindByGuid(Guid)?.NexusUrl;

    public AvailableUpdate? Update
    {
        get => _update;
        set
        {
            if (Set(ref _update, value))
            {
                Raise(nameof(HasUpdate));
                Raise(nameof(UpdateText));
                Raise(nameof(UpdateButtonTip));
                Raise(nameof(UpdateNotes));
                Raise(nameof(HasUpdateNotes));
                Raise(nameof(CanInstallUpdate));
                Raise(nameof(PageUrl));
                Raise(nameof(NexusUrl));
            }
        }
    }

    public bool HasUpdate => Update != null;
    public bool CanInstallUpdate => Update?.Release.DownloadUrl != null;
    public string UpdateText => Update == null ? "" : $"v{VersionText.Display(Update.Release.Version)} available";
    public string? UpdateNotes => Update?.Release.Notes;
    public bool HasUpdateNotes => UpdateNotes != null;
    public string UpdateLabel => IsUninstalled ? "Install" : "Update";
    public string UpdateButtonTip => Update == null
        ? "No update found. Click Check for updates to look again."
        : IsUninstalled
        ? $"Install v{VersionText.Display(Update.Release.Version)} instead of restoring the kept copy"
        : $"Update to v{VersionText.Display(Update.Release.Version)}";

    public IReadOnlyList<BackupInfo> Backups
    {
        get => _backups;
        set
        {
            if (Set(ref _backups, value))
            {
                Raise(nameof(CanRollBack));
                Raise(nameof(RollBackText));
            }
        }
    }

    public bool CanRollBack => IsUninstalled || (CanToggle && Backups.Count > 0);
    public string RollBackLabel => IsUninstalled ? "Restore" : "Roll back";
    public string RollBackText => IsUninstalled ? $"Put the kept copy (v{Unit.Version}) back into the game"
        : Backups.Count > 0 ? $"Roll back to v{Backups[0].Version}" : "No older version kept";
    public string UninstallLabel => IsUninstalled ? "Delete for good" : "Uninstall";
}
