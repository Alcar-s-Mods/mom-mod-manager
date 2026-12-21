using System.Collections.ObjectModel;
using System.Windows;
using ModManager.Core;
using ModManager.Core.Game;
using ModManager.Core.Saves;

namespace ModManager.App.ViewModels;

/// <summary>One school in the Saves tab.</summary>
public sealed class SchoolItem(School school)
{
    public School School { get; } = school;
    public string Name => School.Name;
    public string Detail =>
        $"{School.Saves.Count} {(School.Saves.Count == 1 ? "save" : "saves")}, played {When.Ago(School.LastPlayed)}";
    public string SizeText => Size.Text(School.Bytes);
    public string Exact => $"Last played {School.LastPlayed:MMM d, yyyy h:mm tt}";
}

/// <summary>One save of the selected school.</summary>
public sealed class SaveItem(SaveFile save)
{
    public SaveFile Save { get; } = save;
    public string Name => Save.Name;
    public string Detail => $"Saved {When.Ago(Save.Modified)}";
    public string SizeText => Size.Text(Save.Bytes);
    public string Exact => $"{Save.Modified:MMM d, yyyy h:mm tt}";
}

/// <summary>One backup zip in the Saves tab.</summary>
public sealed class BackupItem(SaveBackup backup)
{
    public SaveBackup Backup { get; } = backup;
    public string Title => Backup.Scope;
    public string Detail => $"Backed up {When.Ago(Backup.Created)}, {Lower(Backup.Reason)}";
    public string SizeText => Size.Text(Backup.Bytes);
    public string Exact => $"{Backup.Created:MMM d, yyyy h:mm tt}";

    private static string Lower(string text) =>
        text.Length > 1 && char.IsUpper(text[0]) && !char.IsUpper(text[1]) ? char.ToLowerInvariant(text[0]) + text[1..] : text;
}

internal static class Size
{
    public static string Text(long bytes) => bytes switch
    {
        < 1024 * 1024 => $"{Math.Max(1, bytes / 1024)} KB",
        >= 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024 * 1024):0.0} GB",
        _ => $"{bytes / (1024.0 * 1024):0.#} MB",
    };
}

/// <summary>Relative times such as "2 hours ago".</summary>
internal static class When
{
    public static string Ago(DateTime local) => Ago(local, DateTime.Now);

    public static string Ago(DateTime local, DateTime now)
    {
        TimeSpan span = now - local;
        if (span < TimeSpan.FromMinutes(1)) return "just now";
        if (span < TimeSpan.FromHours(1)) return Count((int)span.TotalMinutes, "minute");
        if (span < TimeSpan.FromDays(1) && local.Date == now.Date) return Count((int)span.TotalHours, "hour");
        if (local.Date == now.Date.AddDays(-1)) return "yesterday";
        if (span < TimeSpan.FromDays(7)) return Count(Math.Max(2, (now.Date - local.Date).Days), "day");
        return local.Year == now.Year ? $"on {local:MMM d}" : $"on {local:MMM d, yyyy}";
    }

    private static string Count(int n, string unit) => $"{n} {unit}{(n == 1 ? "" : "s")} ago";
}

public sealed partial class MainViewModel
{
    private readonly string _savesRoot = SaveLibrary.DefaultRoot;
    private SaveBackups? _saveBackups;
    private SaveBackups SaveStore => _saveBackups ??= new SaveBackups(_paths.SaveBackups);

    public ObservableCollection<SchoolItem> Schools { get; } = [];
    public ObservableCollection<BackupItem> SaveBackupList { get; } = [];
    public ObservableCollection<SaveItem> SchoolSaves { get; } = [];

    private SaveItem? _selectedSave;
    public SaveItem? SelectedSave { get => _selectedSave; set => Set(ref _selectedSave, value); }

    private SchoolItem? _selectedSchool;
    public SchoolItem? SelectedSchool
    {
        get => _selectedSchool;
        set
        {
            if (!Set(ref _selectedSchool, value))
                return;
            Raise(nameof(HasSelectedSchool));
            SchoolSaves.Clear();
            foreach (SaveFile s in value?.School.Saves ?? [])
                SchoolSaves.Add(new SaveItem(s));
            SelectedSave = null;
        }
    }
    public bool HasSelectedSchool => _selectedSchool != null;

    private BackupItem? _selectedBackup;
    public BackupItem? SelectedBackup { get => _selectedBackup; set => Set(ref _selectedBackup, value); }

    public bool NoSchools => Schools.Count == 0;
    public bool NoSaveBackups => SaveBackupList.Count == 0;
    public string SavesSummary => Schools.Count == 0
        ? "No saves found yet. They appear here once you have played and saved a school."
        : $"{Schools.Count} {(Schools.Count == 1 ? "school" : "schools")}, {Schools.Sum(s => s.School.Saves.Count)} saves. " +
          $"Backups use {Size.Text(_backupBytes)} in the manager's own folder, not the game's.";

    private const long BackupWarnBytes = 2L * 1024 * 1024 * 1024;
    private long _backupBytes;

    /// <summary>Shown above the tabs while backups use more than 2 GB.</summary>
    public bool BackupsLarge => _backupBytes > BackupWarnBytes;
    public string BackupsLargeText => $"Save backups use {Size.Text(_backupBytes)}. Delete ones you no longer need to free up space.";
    public Command ReviewBackupsCommand => _reviewBackups ??= new Command(() => SelectedTab = 2);
    private Command? _reviewBackups;

    public bool BackupSavesBeforeChanges
    {
        get => _settings.BackupSavesBeforeChanges;
        set { _settings.BackupSavesBeforeChanges = value; _settings.Save(_paths); Raise(); }
    }

    private Command? _backUpAll, _backUpSchool, _restoreBackup, _deleteBackup, _openSaveBackups, _refreshSaves, _deleteSave, _deleteSchool;
    public Command DeleteSaveCommand => _deleteSave ??= new Command(DeleteSelectedSave, () => SelectedSave != null);
    public Command DeleteSchoolCommand => _deleteSchool ??= new Command(DeleteSelectedSchool, () => SelectedSchool != null);
    public Command BackUpAllCommand => _backUpAll ??= new Command(() => BackUp(null), () => Schools.Count > 0);
    public Command BackUpSchoolCommand => _backUpSchool ??= new Command(() => BackUp(SelectedSchool?.School), () => SelectedSchool != null);
    public Command RestoreBackupCommand => _restoreBackup ??= new Command(RestoreSelectedBackup, () => SelectedBackup != null);
    public Command DeleteBackupCommand => _deleteBackup ??= new Command(DeleteSelectedBackup, () => SelectedBackup != null);
    public Command OpenSaveBackupsCommand => _openSaveBackups ??= new Command(() =>
    {
        Directory.CreateDirectory(SaveStore.Folder);
        Shell.Reveal(SaveStore.Folder);
    });
    public Command RefreshSavesCommand => _refreshSaves ??= new Command(() =>
    {
        var savesBefore = SaveStamps();
        var backupsBefore = BackupStamps();
        RefreshSaves();
        string saves = ChangeSummary.Describe(savesBefore, SaveStamps(), "save", "saves");
        string backups = ChangeSummary.Describe(backupsBefore, BackupStamps(), "backup", "backups");
        Status = (saves, backups) switch
        {
            ("No changes", "No changes") => "Saves: no changes.",
            (_, "No changes") => $"Saves: {saves}.",
            ("No changes", _) => $"Saves: {backups}.",
            _ => $"Saves: {saves}; {backups}.",
        };
    });

    private Dictionary<string, string> SaveStamps() =>
        Schools.SelectMany(s => s.School.Saves).ToDictionary(f => f.Path, f => f.Modified.Ticks.ToString(), StringComparer.OrdinalIgnoreCase);

    private Dictionary<string, string> BackupStamps() =>
        SaveBackupList.ToDictionary(b => b.Backup.Path, _ => "", StringComparer.OrdinalIgnoreCase);

    /// <summary>Re-reads schools and backups, keeping the selection where possible.</summary>
    public void RefreshSaves()
    {
        string? school = SelectedSchool?.School.Folder;
        string? backup = SelectedBackup?.Backup.Path;
        Schools.Clear();
        foreach (School s in SaveLibrary.Schools(_savesRoot))
            Schools.Add(new SchoolItem(s));
        SaveBackupList.Clear();
        foreach (SaveBackup b in SaveStore.List())
            SaveBackupList.Add(new BackupItem(b));
        _selectedSchool = null;
        SelectedSchool = Schools.FirstOrDefault(s => s.School.Folder == school);
        SelectedBackup = SaveBackupList.FirstOrDefault(b => b.Backup.Path == backup);
        _backupBytes = SaveBackupList.Sum(b => b.Backup.Bytes);
        Raise(nameof(BackupsLarge));
        Raise(nameof(BackupsLargeText));
        Raise(nameof(NoSchools));
        Raise(nameof(NoSaveBackups));
        Raise(nameof(SavesSummary));
    }

    private void BackUp(School? school)
    {
        try
        {
            SaveBackup? made = SaveStore.Create(_savesRoot, school, "Made by you", automatic: false);
            Status = made == null ? "There are no saves to back up." : $"Backed up {made.Scope}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn(e.Message);
        }
        RefreshSaves();
    }

    private void RestoreSelectedBackup()
    {
        SaveBackup backup = SelectedBackup!.Backup;
        if (GameProcess.IsRunning())
        {
            Warn("Mind Over Magic is running. Close the game first, then restore.");
            return;
        }
        if (!Confirm($"Restore the backup of {backup.Scope} from {backup.Created:MMM d, yyyy h:mm tt}?\n\n" +
                     "Saves with the same name are replaced by the backed-up copies. Saves made since then are kept. " +
                     "Your current saves are backed up first, so this can be undone."))
            return;
        try
        {
            SaveStore.Create(_savesRoot, null, "Before restoring a backup", automatic: true);
            SaveStore.PruneAutomatic(_settings.AutomaticSaveBackups);
            int count = SaveStore.Restore(backup, _savesRoot);
            Status = $"Restored {count} {(count == 1 ? "save" : "saves")} of {backup.Scope}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Warn(e.Message);
        }
        RefreshSaves();
    }

    /// <summary>Sends one save, and any files named after it, to the Recycle Bin.</summary>
    private void DeleteSelectedSave()
    {
        SaveFile save = SelectedSave!.Save;
        string school = SelectedSchool!.Name;
        if (GameProcess.IsRunning())
        {
            Warn("Mind Over Magic is running. Close the game first, then delete saves.");
            return;
        }
        if (!Confirm($"Delete the save \"{save.Name}\" of {school}?\n\n" +
                     "It goes to the Windows Recycle Bin, so you can get it back from there until the bin is emptied."))
            return;
        try
        {
            string folder = Path.GetDirectoryName(save.Path)!;
            string file = Path.GetFileName(save.Path);
            foreach (string f in Directory.EnumerateFiles(folder).Where(f => Path.GetFileName(f).StartsWith(file, StringComparison.OrdinalIgnoreCase)))
                Shell.Recycle(f);
            Status = $"Deleted the save \"{save.Name}\". It's in the Recycle Bin.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Warn(e.Message);
        }
        RefreshSaves();
    }

    /// <summary>Sends a whole school to the Recycle Bin after its name is typed.</summary>
    private void DeleteSelectedSchool()
    {
        School school = SelectedSchool!.School;
        if (GameProcess.IsRunning())
        {
            Warn("Mind Over Magic is running. Close the game first, then delete saves.");
            return;
        }
        var dialog = new Views.NameDialog(
            $"Delete the school {school.Name} and all {school.Saves.Count} of its saves?\n\n" +
            "They go to the Windows Recycle Bin, so you can get them back from there until the bin is emptied. " +
            "Your save backups are not touched.\n\nType the school's name to confirm:")
        { Owner = Application.Current.MainWindow, Title = "Delete school" };
        if (dialog.ShowDialog() != true)
            return;
        if (!string.Equals(dialog.Value, school.Name, StringComparison.OrdinalIgnoreCase))
        {
            Warn("The name didn't match, so nothing was deleted.");
            return;
        }
        try
        {
            Shell.Recycle(school.Folder);
            Status = $"Deleted {school.Name}. It's in the Recycle Bin.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Warn(e.Message);
        }
        RefreshSaves();
    }

    private void DeleteSelectedBackup()
    {
        SaveBackup backup = SelectedBackup!.Backup;
        if (!Confirm($"Delete the backup of {backup.Scope} from {backup.Created:MMM d, yyyy h:mm tt}?\n\nThis can't be undone. Your saves themselves are not touched."))
            return;
        try
        {
            SaveStore.Delete(backup);
            Status = "Backup deleted.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn(e.Message);
        }
        RefreshSaves();
    }

    /// <summary>Backs up every save before mods change, at most once an hour, when the option is on.</summary>
    private void AutoBackUpSaves(string reason)
    {
        if (!_settings.BackupSavesBeforeChanges)
            return;
        if (SaveStore.LastAutomatic() is { } last && DateTime.Now - last < TimeSpan.FromHours(1))
            return;
        try
        {
            if (SaveStore.IsUpToDate(_savesRoot))
                return;
            SaveStore.Create(_savesRoot, null, reason, automatic: true);
            SaveStore.PruneAutomatic(_settings.AutomaticSaveBackups);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
