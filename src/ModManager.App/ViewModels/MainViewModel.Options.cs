using System.Collections.ObjectModel;
using ModManager.Core.Install;

namespace ModManager.App.ViewModels;

/// <summary>One older mod version kept by the manager.</summary>
public sealed class ModBackupItem(BackupInfo backup, long bytes, bool installed)
{
    public BackupInfo Backup { get; } = backup;
    public bool Installed { get; } = installed;
    public string Title => $"{Backup.Name} {Backup.Version}";
    public string Detail => $"{Backup.Reason} {When.Ago(Backup.TakenUtc.ToLocalTime())}";
    public string SizeText => Size.Text(bytes);
    public string Exact => $"{Backup.TakenUtc.ToLocalTime():MMM d, yyyy h:mm tt}";
}

public sealed partial class MainViewModel
{
    public static IReadOnlyList<int> KeepChoices { get; } = [1, 2, 3, 5];
    public static IReadOnlyList<int> SaveKeepChoices { get; } = [3, 5, 10];

    private int ModBackupsKept => _settings.KeepModBackups ? Math.Max(1, _settings.BackupsPerMod) : 0;

    public bool KeepModBackups
    {
        get => _settings.KeepModBackups;
        set
        {
            if (!value && _backups.All().Count > 0 &&
                !Confirm("Stop keeping older versions of mods?\n\n" +
                         "Without them, Roll back won't be available and an uninstalled mod can't be brought back. " +
                         "The older versions kept now are deleted for good."))
            {
                Raise();
                return;
            }
            _settings.KeepModBackups = value;
            _settings.Save(_paths);
            if (!value)
                PruneModBackups();
            Raise();
            Raise(nameof(ModBackupRiskVisible));
            Refresh();
        }
    }

    public bool ModBackupRiskVisible => !_settings.KeepModBackups;

    public int BackupsPerMod
    {
        get => Math.Max(1, _settings.BackupsPerMod);
        set
        {
            _settings.BackupsPerMod = value;
            _settings.Save(_paths);
            PruneModBackups();
            Raise();
            Refresh();
        }
    }

    public int AutomaticSaveBackups
    {
        get => _settings.AutomaticSaveBackups;
        set
        {
            _settings.AutomaticSaveBackups = value;
            _settings.Save(_paths);
            SaveStore.PruneAutomatic(value);
            Raise();
            RefreshSaves();
        }
    }

    public ObservableCollection<ModBackupItem> ModBackupList { get; } = [];

    private ModBackupItem? _selectedModBackup;
    public ModBackupItem? SelectedModBackup { get => _selectedModBackup; set => Set(ref _selectedModBackup, value); }

    private long _modBackupBytes;
    public bool NoModBackups => ModBackupList.Count == 0;
    public string ModBackupSummary => ModBackupList.Count == 0
        ? "No older versions are kept right now."
        : $"{ModBackupList.Count} older {(ModBackupList.Count == 1 ? "version" : "versions")}, using {Size.Text(_modBackupBytes)}.";

    private Command? _restoreModBackup, _deleteModBackup, _deleteAllModBackups, _openModBackups, _goToSaves;
    public Command RestoreModBackupCommand => _restoreModBackup ??= new Command(RestoreModBackupAsync,
        () => SelectedModBackup is { Installed: false } && HasGame && !IsBusy);
    public Command DeleteModBackupCommand => _deleteModBackup ??= new Command(DeleteModBackup, () => SelectedModBackup != null && !IsBusy);
    public Command DeleteAllModBackupsCommand => _deleteAllModBackups ??= new Command(DeleteAllModBackups, () => ModBackupList.Count > 0 && !IsBusy);
    public Command OpenModBackupsCommand => _openModBackups ??= new Command(() =>
    {
        Directory.CreateDirectory(_paths.Backups);
        Shell.Reveal(_paths.Backups);
    });
    public Command GoToSavesCommand => _goToSaves ??= new Command(() => SelectedTab = TabSaves);

    private void RefreshModBackups()
    {
        string? keep = SelectedModBackup?.Backup.Folder;
        var installed = new HashSet<string>(_library?.Units.SelectMany(u => u.Guids) ?? [], StringComparer.OrdinalIgnoreCase);
        ModBackupList.Clear();
        _modBackupBytes = 0;
        foreach (BackupInfo b in _backups.All())
        {
            long bytes = Backups.Size(b);
            _modBackupBytes += bytes;
            ModBackupList.Add(new ModBackupItem(b, bytes, b.Guids.Any(installed.Contains)));
        }
        SelectedModBackup = ModBackupList.FirstOrDefault(b => b.Backup.Folder == keep);
        Raise(nameof(NoModBackups));
        Raise(nameof(ModBackupSummary));
    }

    private void PruneModBackups()
    {
        try { _backups.Prune(ModBackupsKept); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Warn(e.Message); }
    }

    private async Task RestoreModBackupAsync()
    {
        BackupInfo backup = SelectedModBackup!.Backup;
        if (!Confirm($"Put {backup.Name} {backup.Version} back into the game?"))
            return;
        await RunAsync($"Restoring {backup.Name}", () =>
        {
            _backups.Restore(backup, _game!.Plugins, _game.DisabledPlugins);
            Status = $"{backup.Name} {backup.Version} is installed again.";
            return Task.CompletedTask;
        }, changesFiles: true);
        Refresh();
    }

    private void DeleteModBackup()
    {
        BackupInfo backup = SelectedModBackup!.Backup;
        if (!Confirm($"Delete the kept copy of {backup.Name} {backup.Version} for good?" +
                     (SelectedModBackup.Installed ? "" : "\n\nThis mod isn't installed, so it can't be brought back afterwards.")))
            return;
        try
        {
            _backups.Delete(backup);
            Status = $"Deleted the kept copy of {backup.Name} {backup.Version}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Warn(e.Message); }
        Refresh();
    }

    private void DeleteAllModBackups()
    {
        if (!Confirm($"Delete all {ModBackupList.Count} older mod versions ({Size.Text(_modBackupBytes)}) for good?\n\n" +
                     "Roll back won't be available until mods are updated again, and uninstalled mods can't be brought back. " +
                     "Saved copies of replaced patcher files are deleted too."))
            return;
        try
        {
            _backups.DeleteAll();
            if (Directory.Exists(_paths.PatcherBackups))
                Directory.Delete(_paths.PatcherBackups, recursive: true);
            Status = "All older mod versions deleted.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Warn(e.Message); }
        Refresh();
    }
}
