using ModManager.Core.BepInEx;
using ModManager.Core.Install;
using ModManager.Core.Updates;

namespace ModManager.App.ViewModels;

/// <summary>Mod actions: toggle, install, update, roll back, uninstall.</summary>
public sealed partial class MainViewModel
{
    private async Task ToggleAsync(ModItem item, bool enable)
    {
        // Rebuilds the list after the switch's binding completes.
        await Task.Yield();
        await RunAsync(enable ? $"Enabling {item.Name}" : $"Disabling {item.Name}", () =>
        {
            if (enable) _library!.Enable(item.Unit);
            else _library!.Disable(item.Unit);
            return Task.CompletedTask;
        }, changesFiles: true);
        Refresh();
    }

    private async Task PickAndInstallZipAsync()
    {
        string[] zips = FilePicker.Open("Install a mod", "Mod zip (*.zip)|*.zip", multiselect: true);
        if (zips.Length > 0)
            await InstallZipsAsync(zips);
    }

    /// <summary>Installs dropped or picked zips, one after another.</summary>
    public async Task InstallZipsAsync(IEnumerable<string> zips)
    {
        if (!HasGame)
            return;
        foreach (string zip in zips.Where(z => z.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
            await RunAsync($"Installing {Path.GetFileName(zip)}", () => { InstallZip(zip); return Task.CompletedTask; }, changesFiles: true);
        Refresh();
    }

    private InstallResult InstallZip(string zip, string? expectedGuid = null)
    {
        AutoBackUpSaves("Before installing or updating mods");
        InstallResult result = new ZipInstaller(_game!, _paths, _backups).Install(zip, _library!, expectedGuid,
            others => Confirm($"This download would also replace:\n\n{string.Join("\n", others.Select(o => "• " + o))}\n\nReplace them? Copies are kept so you can roll back."));
        _backups.Prune(ModBackupsKept);
        string replaced = result.Replaced.Count > 0 ? $" (replaced v{result.Replaced[0].Version})" : "";
        Status = $"Installed {string.Join(", ", result.Installed.Select(Path.GetFileName))}{replaced}.";
        return result;
    }

    /// <summary>Downloads a known mod's release, checks its checksum when one is published, and installs it only if it holds that mod.</summary>
    private Task DownloadAndInstallAsync(ReleaseInfo release, string expectedGuid) =>
        WithDownloadAsync(release.DownloadUrl!, release.Sha256, zip => InstallZip(zip, expectedGuid));

    /// <summary>Downloads a file to the downloads folder, hands it to <paramref name="use"/>, then deletes it.</summary>
    private async Task WithDownloadAsync(string url, string? sha256, Action<string> use)
    {
        string file = Path.Combine(_paths.Downloads, Path.GetFileName(new Uri(url).LocalPath));
        await _http.DownloadAsync(url, file, sha256);
        try { use(file); }
        finally { File.Delete(file); }
    }

    private async Task UpdateAsync(ModItem item)
    {
        ReleaseInfo release = item.Update!.Release;
        if (release.DownloadUrl == null)
        {
            // The source only names a page (a JSON manifest or a release without a zip).
            Shell.OpenUrl(release.PageUrl ?? release.NexusUrl);
            return;
        }
        NotesHistory.Record(item.Guid, release.Version, release.Notes);
        await RunAsync($"Updating {item.Name} to v{VersionText.Display(release.Version)}",
            () => DownloadAndInstallAsync(release, item.Guid), changesFiles: true);
        Refresh();
    }

    /// <summary>Installs every update that has a download, one after another, then refreshes once.</summary>
    private async Task UpdateAllAsync()
    {
        var targets = Mods.Where(m => m.CanInstallUpdate && !m.IsUninstalled).Select(m => (m.Name, m.Guid, m.Update!.Release)).ToList();
        foreach ((_, string guid, ReleaseInfo release) in targets)
            NotesHistory.Record(guid, release.Version, release.Notes);
        var done = new List<string>();
        var failed = new List<string>();
        await RunAsync($"Updating {targets.Count} mods", async () =>
        {
            foreach ((string name, string guid, ReleaseInfo release) in targets)
            {
                Status = $"Updating {name} to v{VersionText.Display(release.Version)}...";
                try
                {
                    await DownloadAndInstallAsync(release, guid);
                    done.Add(name);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InstallException or HttpRequestException or TaskCanceledException or InvalidDataException)
                {
                    failed.Add($"{name} ({e.Message})");
                }
            }
            Status = (done.Count > 0 ? $"Updated {string.Join(", ", done)}." : "") +
                     (failed.Count > 0 ? $" Couldn't update: {string.Join("; ", failed)}." : "");
        }, changesFiles: true);
        Refresh();
    }

    private async Task CheckUpdatesAsync()
    {
        await RunAsync("Checking for updates", async () =>
        {
            UpdateChecker.Result result = await _updates.CheckAsync(
                _library!.Units.Concat(KeptUninstalled(_library.Units).Select(k => k.Unit)).ToList());
            _lastUpdates = result.Updates;
            await CheckBepInExAsync();
            await CheckSelfAsync();
            string bepInEx = BepInExUpdateAvailable ? $" BepInEx {BepInExSetup.Tested.Version} is available on the BepInEx tab." : "";
            string unpublished = result.NotPublished.Count == 0 ? ""
                : $" Not checked, no public release yet: {string.Join(", ", result.NotPublished)}.";
            Status = (result.Errors.Count > 0
                ? "Some update checks failed: " + string.Join("; ", result.Errors) + "."
                : result.Updates.Count == 0 ? "All mods are up to date." : "") + unpublished + bepInEx;
        }, changesFiles: false);
        Refresh();
    }

    private async Task InstallCatalogAsync(CatalogItem item)
    {
        await RunAsync($"Installing {item.Name}", async () =>
        {
            ReleaseInfo? release = await _updates.LatestAsync(item.Entry);
            if (release?.DownloadUrl == null)
            {
                Shell.OpenUrl(item.Entry.GitHubUrl);
                Status = $"{item.Name} has no zip to install on GitHub; its page was opened instead.";
                return;
            }
            await DownloadAndInstallAsync(release, item.Entry.Guid);
        }, changesFiles: true);
        Refresh();
    }

    private async Task ReinstallSelectedAsync()
    {
        ModItem item = Selected!;
        string? config = ConfigPath(item);
        if (!Confirm($"Reinstall {item.Name}?\n\nThe newest version is downloaded from the mod's page and replaces the installed files."))
            return;
        bool resetSettings = config != null &&
            Confirm($"Also reset {item.Name}'s settings to their defaults?\n\nChoose Yes if its settings seem broken. A copy of the old settings file is kept beside it as a .bak file.");
        await RunAsync($"Reinstalling {item.Name}", async () =>
        {
            ReleaseInfo? release = await _updates.LatestForAsync(item.Unit);
            if (release?.DownloadUrl == null)
            {
                Status = $"{item.Name} has no download to reinstall from. Its page was opened instead.";
                Shell.OpenUrl(item.PageUrl);
                return;
            }
            if (resetSettings)
            {
                File.Copy(config!, config + ".bak", overwrite: true);
                File.Delete(config!);
            }
            await DownloadAndInstallAsync(release, item.Guid);
            Status = $"Reinstalled {item.Name} {VersionText.Display(release.Version)}." +
                     (resetSettings ? " Its settings return to defaults the next time you start the game." : "");
        }, changesFiles: true);
        Refresh();
    }

    private async Task RollBackSelectedAsync()
    {
        ModItem item = Selected!;
        if (item.IsUninstalled)
        {
            await RestoreKeptAsync(item);
            return;
        }
        BackupInfo backup = item.Backups[0];
        if (!Confirm($"Replace {item.Name} {item.Version} with the saved v{backup.Version}?"))
            return;
        await RunAsync($"Rolling back {item.Name}", () =>
        {
            _backups.Take(item.Unit, Backups.RolledBack);
            _backups.Restore(backup, _game!.Plugins, _game.DisabledPlugins);
            _backups.Prune(ModBackupsKept);
            Status = $"{item.Name} is back to v{backup.Version}.";
            return Task.CompletedTask;
        }, changesFiles: true);
        Refresh();
    }

    private async Task RestoreKeptAsync(ModItem item)
    {
        BackupInfo kept = item.KeptCopy!;
        if (!Confirm($"Put {item.Name} v{kept.Version} back into the game?"))
            return;
        await RunAsync($"Restoring {item.Name}", () =>
        {
            _backups.Restore(kept, _game!.Plugins, _game.DisabledPlugins);
            Status = $"{item.Name} v{kept.Version} is back{(kept.WasEnabled ? "" : ", turned off as it was")}.";
            return Task.CompletedTask;
        }, changesFiles: true);
        Refresh();
    }

    /// <summary>Returns every mod updated since the manager was opened to the version it had before.</summary>
    private async Task RollBackRecentAsync()
    {
        var targets = Mods.Where(m => m.UpdatedThisSession)
            .Select(m => (Item: m, Backup: m.Backups
                .Where(b => b.Reason == Backups.Replaced && b.TakenUtc >= _sessionStartUtc)
                .OrderBy(b => b.TakenUtc).First()))
            .ToList();
        string list = string.Join("\n", targets.Select(t => $"• {t.Item.Name}: {t.Item.Version} back to v{t.Backup.Version}"));
        if (!Confirm($"Roll back every mod updated since you opened the manager?\n\n{list}\n\n" +
                     "Then you can update them again one at a time to find which one causes a problem."))
            return;
        await RunAsync("Rolling back recent updates", () =>
        {
            foreach ((ModItem item, BackupInfo backup) in targets)
            {
                _backups.Take(item.Unit, Backups.RolledBack);
                _backups.Restore(backup, _game!.Plugins, _game.DisabledPlugins);
            }
            _backups.Prune(ModBackupsKept);
            Status = $"Rolled back {string.Join(", ", targets.Select(t => t.Item.Name))}.";
            return Task.CompletedTask;
        }, changesFiles: true);
        Refresh();
    }

    private async Task UninstallSelectedAsync()
    {
        ModItem item = Selected!;
        if (item.IsUninstalled)
        {
            await DeleteKeptAsync(item);
            return;
        }
        bool keepCopy;
        if (_settings.KeepModBackups)
        {
            int choice = Views.ChoiceDialog.Ask($"Uninstall {item.Name}?",
                "Keep a copy: the mod is removed from the game but stays in your list as Uninstalled, so you can restore it in one click.\n\n" +
                "Delete for good: the mod is removed from your computer. To use it again you'd download it again.",
                ["Keep a copy", "Delete for good", "Cancel"]);
            if (choice is < 0 or 2)
                return;
            keepCopy = choice == 0;
        }
        else
        {
            if (!Confirm($"Uninstall {item.Name}?\n\nKeeping older versions is turned off in Settings, so the mod is deleted from your computer for good."))
                return;
            keepCopy = false;
        }
        string? config = ConfigPath(item);
        bool removeConfig = config != null && Confirm($"Also delete its settings file ({Path.GetFileName(config)})?");
        await RunAsync($"Uninstalling {item.Name}", () =>
        {
            BackupInfo copy = _backups.Take(item.Unit, Backups.Uninstalled);
            if (keepCopy)
                _backups.Prune(ModBackupsKept);
            else
                _backups.Delete(copy);
            if (removeConfig)
                File.Delete(config!);
            Status = keepCopy ? $"Uninstalled {item.Name}. It stays in the list so you can restore it." : $"Uninstalled and deleted {item.Name}.";
            return Task.CompletedTask;
        }, changesFiles: true);
        Refresh();
    }

    private async Task DeleteKeptAsync(ModItem item)
    {
        IReadOnlyList<BackupInfo> copies = _backups.For(item.Unit.Guids);
        string older = copies.Count > 1 ? $" and {copies.Count - 1} older {(copies.Count == 2 ? "version" : "versions")}" : "";
        if (!Confirm($"Delete {item.Name} for good?\n\nThe kept copy{older} are removed from your computer and it leaves this list. " +
                     "To use it again you'd download it again."))
            return;
        await RunAsync($"Deleting {item.Name}", () =>
        {
            foreach (BackupInfo b in copies)
                _backups.Delete(b);
            Status = $"Deleted {item.Name}.";
            return Task.CompletedTask;
        }, changesFiles: true);
        Refresh();
    }

    /// <summary>Installs or updates BepInEx. Buttons install in one click; the start-up offer asks first.</summary>
    private async Task InstallBepInExAsync(bool ask)
    {
        BepInExStatus status = BepInExSetup.Status(_game!);
        bool unknown = status.Installed && !VersionText.TryParse(status.Version, out _);
        bool downgrade = status.Installed && VersionText.IsNewer(status.Version, BepInExSetup.Tested.Version);
        string question = unknown
            ? $"The installed BepInEx version can't be read. Replace it with the tested BepInEx {BepInExSetup.Tested.Version}? Your mods and settings are kept."
            : BepInExUpdateAvailable
            ? $"Update BepInEx from {status.Version} to {BepInExSetup.Tested.Version}? Your mods and settings are kept."
            : downgrade
            ? $"BepInEx {status.Version} is installed, which is newer than the version tested with the manager. Replace it with the tested {BepInExSetup.Tested.Version} (older)? Your mods and settings are kept."
            : status.Installed
            ? $"{status.Describe()} is installed. Reinstall BepInEx {BepInExSetup.Tested.Version}? Your mods and settings are kept."
            : "Mods for Mind Over Magic need BepInEx, a free mod loader. Download it from its official GitHub page and install it into the game folder now?\n\nYou can also do this later from the Getting Started guide.";
        if ((ask || downgrade || unknown) && !Confirm(question))
            return;
        await RunAsync("Installing BepInEx", async () =>
        {
            (string version, string url, string sha256) = BepInExSetup.Tested;
            await WithDownloadAsync(url, sha256, zip => BepInExSetup.InstallFromZip(zip, _game!, _paths.Staging));
            Status = $"BepInEx {version} installed. Start the game once so it can finish setting up.";
        }, changesFiles: true);
        Refresh();
    }
}
