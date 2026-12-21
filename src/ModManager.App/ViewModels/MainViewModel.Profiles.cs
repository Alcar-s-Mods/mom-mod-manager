using System.Windows;
using ModManager.Core.Catalog;
using ModManager.Core.Game;
using ModManager.Core.Install;
using ModManager.Core.Profiles;
using ModManager.Core.Updates;

namespace ModManager.App.ViewModels;

/// <summary>Profiles.</summary>
public sealed partial class MainViewModel
{
    private void SaveProfile()
    {
        var dialog = new Views.NameDialog("Save the current mods, and which are on, as a profile named:",
            SelectedProfile?.Name ?? "My mods", "Include the mods' settings files", true)
        { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true)
            return;
        if (_profiles.Exists(dialog.Value) && !Confirm($"Replace the profile \"{dialog.Value}\"?"))
            return;
        Profile profile = Profile.Capture(dialog.Value, _library!.Refresh(), dialog.OptionChecked ? _game!.Config : null);
        _profiles.Save(profile);
        Refresh();
        SelectedProfile = Profiles.FirstOrDefault(p => p.Name == profile.Name);
        Status = $"Saved profile \"{profile.Name}\" ({profile.Mods.Count} mods).";
    }

    private async Task ApplyProfileAsync()
    {
        Profile profile = SelectedProfile!;
        bool settings = profile.ConfigFiles.Count > 0 &&
            Confirm($"Also apply the {profile.ConfigFiles.Count} settings files saved in \"{profile.Name}\"? Your current settings files are backed up first.");
        ProfileApplyResult? result = null;
        await RunAsync($"Applying profile \"{profile.Name}\"", () =>
        {
            result = _profiles.Apply(profile, _library!, _game!, settings);
            Status = $"Profile \"{profile.Name}\": {result.Enabled.Count} turned on, {result.Disabled.Count} turned off" +
                     (settings ? $", {result.SettingsWritten.Count} settings files written." : ".");
            return Task.CompletedTask;
        }, changesFiles: true);
        Refresh();

        if (result is { Missing.Count: > 0 })
            await OfferMissingAsync(result.Missing);
    }

    /// <summary>Offers to install a profile's missing mods that have a GitHub source.</summary>
    private async Task OfferMissingAsync(IReadOnlyList<ProfileMod> missing)
    {
        var installable = missing
            .Select(m => (Mod: m, Url: ReleaseSources.HttpsOrNull(m.UpdateUrl) ?? ModCatalog.FindByGuid(m.Key)?.GitHubUrl))
            .Where(x => x.Url != null && ReleaseSources.IsGitHubRepo(x.Url))
            .ToList();
        string list = string.Join("\n", missing.Select(m => $"• {m.Name} {m.Version}"));
        if (installable.Count == 0)
        {
            Warn($"These mods in the profile aren't installed, and the manager doesn't know where to download them:\n\n{list}");
            return;
        }
        if (!Confirm($"These mods in the profile aren't installed:\n\n{list}\n\nDownload and install the {installable.Count} that have a GitHub page?"))
            return;
        foreach ((ProfileMod mod, string? url) in installable)
        {
            await RunAsync($"Installing {mod.Name}", async () =>
            {
                ReleaseInfo? release = await _updates.LatestAsync(new CatalogEntry(mod.Key, mod.Name, "", "", url!, mod.NexusUrl));
                if (release?.DownloadUrl == null)
                {
                    Status = $"{mod.Name} has no zip on GitHub.";
                    return;
                }
                await DownloadAndInstallAsync(release.DownloadUrl);
            }, changesFiles: true);
        }
        Refresh();
    }

    private void ExportProfile()
    {
        string? path = FilePicker.Save("Export profile", SelectedProfile!.Name + ".json", "Mod profile (*.json)|*.json");
        if (path == null)
            return;
        ProfileStore.Export(SelectedProfile, path);
        Status = $"Exported \"{SelectedProfile.Name}\". Anyone with the manager can import it.";
    }

    private void ImportProfile()
    {
        string? path = FilePicker.Open("Import profile", "Mod profile (*.json)|*.json").FirstOrDefault();
        if (path == null)
            return;
        try
        {
            Profile profile = _profiles.Import(path);
            Refresh();
            SelectedProfile = Profiles.FirstOrDefault(p => p.Name == profile.Name);
            Status = $"Imported \"{profile.Name}\". Click Apply to use it.";
        }
        catch (Exception e) when (e is IOException or InstallException)
        {
            Warn(e.Message);
        }
    }

    private void DeleteProfile()
    {
        if (!Confirm($"Delete the profile \"{SelectedProfile!.Name}\"? Your mods aren't changed."))
            return;
        _profiles.Delete(SelectedProfile.Name);
        Refresh();
    }

    private void OpenLog() => new Views.LogWindow(_game!.LogFile) { Owner = Application.Current.MainWindow }.Show();

    private void ChooseFolder()
    {
        GameInstall? steam = GameLocator.Find(SteamPaths.Candidates());
        if (steam != null && !SameFolder(steam.Root, _game?.Root) &&
            Confirm($"Steam has Mind Over Magic here:\n{steam.Root}\n\nUse this folder?"))
        {
            SetGame(steam);
            Status = $"Using the game folder {steam.Root}.";
            return;
        }

        string? folder = FilePicker.Folder("Choose the Mind Over Magic folder", steam?.Root ?? _game?.Root);
        if (folder == null)
            return;
        if (!GameInstall.LooksLikeGame(folder))
        {
            Warn($"{folder}\n\ndoesn't contain {GameInstall.ExeName}. Choose the folder the game is installed in.");
            return;
        }
        SetGame(new GameInstall(folder, GameLocator.BuildIdFor(folder)));
        Status = $"Using the game folder {folder}.";
    }

    private static bool SameFolder(string a, string? b) =>
        b != null && string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
}
