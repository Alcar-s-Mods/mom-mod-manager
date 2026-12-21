using System.Collections.ObjectModel;
using System.Windows;
using ModManager.Core;
using ModManager.Core.BepInEx;
using ModManager.Core.Catalog;
using ModManager.Core.Game;
using ModManager.Core.Install;
using ModManager.Core.Mods;
using ModManager.Core.Profiles;
using ModManager.Core.Updates;

namespace ModManager.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    internal const string Title = "Mind Over Magic Mod Manager";

    private readonly AppPaths _paths = StartLog(AppPaths.Default(App.Profile));
    private NotesHistory? _notesHistory;
    private NotesHistory NotesHistory => _notesHistory ??= new NotesHistory(System.IO.Path.Combine(_paths.Root, "release-notes.json"));

    private static AppPaths StartLog(AppPaths paths)
    {
        AppLog.Start(paths.Root);
        return paths;
    }
    private readonly Settings _settings;
    private readonly HttpFetcher _http;
    private readonly Backups _backups;
    private readonly UpdateChecker _updates;
    private readonly ProfileStore _profiles;

    private GameInstall? _game;
    private ModLibrary? _library;
    private ModItem? _selected;
    private string _status = "";
    private bool _busy;
    private IReadOnlyList<AvailableUpdate> _lastUpdates = [];
    private readonly DateTime _sessionStartUtc = DateTime.UtcNow;
    private string _search = "";
    private Profile? _selectedProfile;

    public ObservableCollection<ModItem> Mods { get; } = [];
    public ObservableCollection<Profile> Profiles { get; } = [];
    public ObservableCollection<CatalogItem> Catalog { get; } = new(ModCatalog.Entries.Select(e => new CatalogItem(e)));

    public MainViewModel()
    {
        _settings = Settings.Load(_paths);
#if TEST_BUILD
        ApplyTestProfile();
#endif
        _http = new HttpFetcher(_paths.HttpCache);
        _backups = new Backups(_paths.Backups);
        _updates = new UpdateChecker(_http);
        _profiles = new ProfileStore(_paths);
        System.Windows.Data.CollectionViewSource.GetDefaultView(Mods).Filter = o => Matches((ModItem)o);

        ChooseFolderCommand = new Command(ChooseFolder, () => !IsBusy);
        InstallBepInExCommand = new Command(() => InstallBepInExAsync(ask: false), () => HasGame && !IsBusy);
        LaunchGameCommand = new Command(LaunchGame, () => HasGame && App.Profile == null);
        OpenLogCommand = new Command(OpenLog, () => HasGame && File.Exists(_game!.LogFile));
        OpenGameFolderCommand = new Command(() => Shell.Reveal(_game!.Root), () => HasGame);
        RefreshCommand = new Command(() =>
        {
            var before = ModStamps();
            Refresh();
            Status = $"Mods: {ChangeSummary.Describe(before, ModStamps(), "mod", "mods").ToLowerInvariant()}.";
        }, () => HasGame && !IsBusy);
        CheckUpdatesCommand = new Command(CheckUpdatesAsync, () => HasGame && !IsBusy);
        InstallZipCommand = new Command(PickAndInstallZipAsync, () => HasGame && !IsBusy);
        UpdateAllCommand = new Command(UpdateAllAsync, () => HasGame && !IsBusy && Mods.Any(m => m.CanInstallUpdate));

        UpdateSelectedCommand = new Command(() => UpdateAsync(Selected!), () => Selected?.HasUpdate == true && !IsBusy);
        UpdateItemCommand = new Command(p => UpdateAsync((ModItem)p!), p => p is ModItem { HasUpdate: true } && !IsBusy);
        ReinstallCommand = new Command(ReinstallSelectedAsync,
            () => Selected is { } s && (s.CanToggle || s.IsUninstalled) && s.Unit.Main != null && UpdateChecker.SourceUrl(s.Unit.Main) != null && !IsBusy);
        OpenModFolderCommand = new Command(() => Shell.Reveal(Selected!.Location), () => Selected != null);
        OpenConfigCommand = new Command(EditSettings, () => Selected != null && ConfigPath(Selected) != null);
        OpenPageCommand = new Command(() => Shell.OpenUrl(Selected!.PageUrl), () => Selected?.PageUrl != null);
        OpenReleaseNotesCommand = new Command(() => Shell.OpenUrl(Selected!.ReleasesUrl), () => Selected?.ReleasesUrl != null);
        OpenNexusCommand = new Command(() => Shell.OpenUrl(Selected!.NexusUrl), () => Selected?.NexusUrl != null);
        RollBackCommand = new Command(RollBackSelectedAsync, () => Selected?.CanRollBack == true && !IsBusy);
        RollBackRecentCommand = new Command(RollBackRecentAsync, () => Mods.Any(m => m.UpdatedThisSession) && !IsBusy);
        UninstallCommand = new Command(UninstallSelectedAsync, () => Selected is { } s && (s.CanToggle || s.IsUninstalled) && !IsBusy);

        ApplyProfileCommand = new Command(ApplyProfileAsync, () => HasGame && SelectedProfile != null && !IsBusy);
        SaveProfileCommand = new Command(SaveProfile, () => HasGame && !IsBusy);
        ExportProfileCommand = new Command(ExportProfile, () => SelectedProfile != null);
        ImportProfileCommand = new Command(ImportProfile, () => !IsBusy);
        DeleteProfileCommand = new Command(DeleteProfile, () => SelectedProfile != null && !IsBusy);

        InstallCatalogCommand = new Command(p => InstallCatalogAsync((CatalogItem)p!), p => p is CatalogItem && HasGame && !IsBusy);
        OpenCatalogPageCommand = new Command(p => { Shell.OpenUrl(((CatalogItem)p!).Entry.GitHubUrl); return Task.CompletedTask; });
        OpenCatalogNexusCommand = new Command(p => { Shell.OpenUrl(((CatalogItem)p!).Entry.NexusUrl); return Task.CompletedTask; });
        RefreshSaves();
        FilterHelp();
    }

    // ---- Bindings ----------------------------------------------------------------------------

    public Command ChooseFolderCommand { get; }
    public Command InstallBepInExCommand { get; }
    public Command LaunchGameCommand { get; }
    public Command OpenLogCommand { get; }
    public Command OpenGameFolderCommand { get; }
    public Command RefreshCommand { get; }
    public Command CheckUpdatesCommand { get; }
    public Command InstallZipCommand { get; }
    public Command UpdateAllCommand { get; }
    public Command UpdateSelectedCommand { get; }
    public Command UpdateItemCommand { get; }
    public Command ReinstallCommand { get; }
    public Command OpenModFolderCommand { get; }
    public Command OpenConfigCommand { get; }
    public Command OpenPageCommand { get; }
    public Command OpenReleaseNotesCommand { get; }
    public Command OpenNexusCommand { get; }
    public Command RollBackCommand { get; }
    public Command RollBackRecentCommand { get; }
    public Command UninstallCommand { get; }
    public Command ApplyProfileCommand { get; }
    public Command SaveProfileCommand { get; }
    public Command ExportProfileCommand { get; }
    public Command ImportProfileCommand { get; }
    public Command DeleteProfileCommand { get; }
    public Command InstallCatalogCommand { get; }
    public Command OpenCatalogPageCommand { get; }
    public Command OpenCatalogNexusCommand { get; }

    public bool HasGame => _game != null;
    public bool NoGame => _game == null;
    public string GameText => _game == null ? "Mind Over Magic wasn't found. Choose its folder." : _game.Root;
    public string BuildText => _game?.SteamBuildId is { } b ? $"Steam build {b}" : "";

    /// <summary>Second header line: loader and game build. The folder itself is in the tooltip.</summary>
    public string HeaderInfo => _game == null ? GameText
        : string.Join("   ·   ", new[] { BepInExText, BuildText }.Where(t => t.Length > 0));

    public string BepInExText => _game == null ? "" : BepInExSetup.Status(_game).Describe();
    public bool NeedsBepInEx => _game != null && !BepInExSetup.Status(_game).Installed;

    // ---- Getting started guide, game updates, help ---------------------------------------

    private int _selectedTab;
    private bool _gameUpdated;

    public int SelectedTab { get => _selectedTab; set => Set(ref _selectedTab, value); }

    private bool Step1Done => HasGame;
    private bool Step2Done => Step1Done && BepInExSetup.Status(_game!).Installed;
    private bool Step3Done => Step2Done && BepInExSetup.Status(_game!).HasRunOnce;
    private bool Step4Done => Step3Done && _library!.Units.Any(u => !u.IsDevOnly);

    public bool ShowGuide => _guideForced || !Step2Done || (!_settings.GuideHidden && !Step4Done);
    private bool _guideForced;

    public Command ShowGuideAgainCommand => _showGuideAgain ??= new Command(() =>
    {
        _settings.GuideHidden = false;
        _settings.Save(_paths);
        _guideForced = true;
        RaiseGuide();
    });
    private Command? _showGuideAgain;
    public bool GuideStep2Current => Step1Done && !Step2Done;
    public bool GuideStep3Current => Step2Done && !Step3Done;
    public bool GuideStep4Current => Step3Done && !Step4Done;

    private static string Mark(bool done) => done ? "\u2713" : "\u25CB";
    public string GuideStep1 => Step1Done ? $"{Mark(true)}  1. Mind Over Magic found."
        : $"{Mark(false)}  1. Find Mind Over Magic. It wasn't found in your Steam libraries; choose the folder it is installed in.";
    public string GuideStep2 => Step2Done ? $"{Mark(true)}  2. BepInEx, the mod loader, is installed."
        : $"{Mark(false)}  2. Install BepInEx, the free mod loader every mod needs. The manager downloads it from its official GitHub page.";
    public string GuideStep3 => Step3Done ? $"{Mark(true)}  3. BepInEx has finished setting up."
        : $"{Mark(false)}  3. Start the game once, then close it. BepInEx finishes setting up on the first start.";
    public string GuideStep4 => Step4Done ? $"{Mark(true)}  4. You have your first mod. Have fun!"
        : $"{Mark(false)}  4. Add your first mod from the Get Mods tab.";

    public Command HideGuideCommand => _hideGuide ??= new Command(() =>
    {
        _settings.GuideHidden = true;
        _guideForced = false;
        _settings.Save(_paths);
        RaiseGuide();
    }, () => Step2Done);
    private Command? _hideGuide;

    public Command GoToGetModsCommand => _goToGetMods ??= new Command(() => SelectedTab = 1);
    private Command? _goToGetMods;

    public bool GameUpdated { get => _gameUpdated; private set => Set(ref _gameUpdated, value); }
    public Command DismissGameUpdatedCommand => _dismissGameUpdated ??= new Command(() => GameUpdated = false);
    private Command? _dismissGameUpdated;

    private static readonly string SavesFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Sparkypants", "Mind Over Magic", "saves");
    public Command OpenSavesCommand { get; } = new(() => Shell.Reveal(SavesFolder), () => Directory.Exists(SavesFolder));

    /// <summary>Re-reads the guide's state, e.g. when the window is focused again after the game ran.</summary>
    public void RaiseGuide()
    {
        foreach (string name in new[] { nameof(ShowGuide), nameof(GuideStep1), nameof(GuideStep2), nameof(GuideStep3), nameof(GuideStep4),
                                        nameof(GuideStep2Current), nameof(GuideStep3Current), nameof(GuideStep4Current) })
            Raise(name);
        RaiseBepInEx();
        Raise(nameof(BepInExText));
        Raise(nameof(HeaderInfo));
    }

    private void NoteGameBuild(GameInstall game)
    {
        if (game.SteamBuildId is not { } build)
            return;
        if (_settings.LastBuildId != null && _settings.LastBuildId != build)
            GameUpdated = true;
        _settings.LastBuildId = build;
        _settings.Save(_paths);
    }

    internal int UpdateCount => Mods.Count(m => m.HasUpdate && !m.IsUninstalled);

    public bool HasUpdates => UpdateCount > 0;

    public string UpdateSummary => UpdateCount switch
    {
        0 => "",
        1 => "1 update available",
        int n => $"{n} updates available",
    };

    public bool IsEmpty => HasGame && Mods.Count == 0;

    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value))
                System.Windows.Data.CollectionViewSource.GetDefaultView(Mods).Refresh();
        }
    }

    private bool Matches(ModItem item) =>
        Search.Length == 0 ||
        item.Name.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
        item.Guid.Contains(Search, StringComparison.OrdinalIgnoreCase);

    public Profile? SelectedProfile
    {
        get => _selectedProfile;
        set => Set(ref _selectedProfile, value);
    }

    /// <summary>The "Mods" switch in the header: off plays the game without BepInEx, nothing uninstalled.</summary>
    public bool HasLoaderSwitch => _game != null && BepInExSetup.IsLoaderEnabled(_game) != null;

    public bool LoaderEnabled
    {
        get => _game != null && BepInExSetup.IsLoaderEnabled(_game) == true;
        set => _ = SetLoaderAsync(value);
    }

    public ModItem? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
                Raise(nameof(HasSelection));
        }
    }

    public bool HasSelection => Selected != null;

    public string Status
    {
        get => _status;
        private set
        {
            if (Set(ref _status, value) && value.Length > 0 && !value.EndsWith("..."))
                AppLog.Info(value);
        }
    }

    public bool IsBusy
    {
        get => _busy;
        private set
        {
            if (Set(ref _busy, value))
                // Re-evaluates every button's enabled state.
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool DevMode
    {
        get => _settings.DevMode;
        set
        {
            _settings.DevMode = value;
            _settings.Save(_paths);
            Raise();
            Refresh();
            FilterHelp();
            // Announced only when turned on.
            Status = value ? "Developer mode on: BepInEx\\scripts builds and the log are shown. Ctrl+Shift+D turns it off." : "";
        }
    }

    public Command ToggleDevModeCommand => _toggleDev ??= new Command(() => DevMode = !DevMode);
    private Command? _toggleDev;

    public AppInfo About { get; } = new();
    public Command OpenAboutGitHubCommand { get; } = new(() => Shell.OpenUrl(AppInfo.GitHubUrl), () => AppInfo.GitHubUrl != null);
    public Command OpenAboutNexusCommand { get; } = new(() => Shell.OpenUrl(AppInfo.NexusUrl), () => AppInfo.NexusUrl != null);
    public Command OpenAboutSubmitCommand { get; } = new(() => Shell.OpenUrl(AppInfo.SubmitUrl), () => AppInfo.SubmitUrl != null);

    public Command OpenNexusGameCommand => _openNexusGame ??= new Command(() => Shell.OpenUrl(ModCatalog.NexusGamePage));
    private Command? _openNexusGame;

    public bool CheckForUpdates
    {
        get => _settings.CheckForUpdates;
        set
        {
            _settings.CheckForUpdates = value;
            _settings.Save(_paths);
            Raise();
        }
    }

    // ---- Start-up and refresh ------------------------------------------------------------

    public async Task StartAsync()
    {
        string? folder = _settings.GameFolder;
        if (folder != null && GameInstall.LooksLikeGame(folder))
            SetGame(new GameInstall(folder, GameLocator.BuildIdFor(folder)));
        else
            SetGame(GameLocator.Find(SteamPaths.Candidates()));

        if (HasGame && NeedsBepInEx)
            await InstallBepInExAsync(ask: true);

        await LoadCatalogAsync();
        if (CheckForUpdates)
        {
            await CheckSelfAsync();
            if (HasGame)
                await CheckUpdatesAsync();
        }
    }

    /// <summary>Replaces the built-in one-click list with the online one when it can be read.</summary>
    private async Task LoadCatalogAsync()
    {
        CatalogSource.Result result = await CatalogSource.LoadAsync(_http);
        if (!result.FromOnline)
            return;
        ModCatalog.Current = result.Entries;
        Catalog.Clear();
        foreach (CatalogEntry entry in result.Entries)
            Catalog.Add(new CatalogItem(entry));
        Refresh();
    }

    private void SetGame(GameInstall? game)
    {
        _game = game;
        _library = game == null ? null : new ModLibrary(game);
        if (game != null)
        {
            _settings.GameFolder = game.Root;
            _settings.Save(_paths);
            NoteGameBuild(game);
        }
        Raise(nameof(HasGame));
        Raise(nameof(NoGame));
        Raise(nameof(GameText));
        Raise(nameof(BuildText));
        Raise(nameof(HeaderInfo));
        Refresh();
    }

    private Dictionary<string, string> ModStamps() =>
        Mods.GroupBy(m => m.Unit.EntryName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => string.Join("|", g.Select(m => $"{m.Version}/{m.Unit.State}")), StringComparer.OrdinalIgnoreCase);

    public void Refresh()
    {
        RefreshSaves();
        string? keep = Selected?.Unit.EntryName;
        Mods.Clear();
        if (_library != null)
        {
            IReadOnlyList<ModUnit> units = _library.Refresh();
            AddLogProblems(units);
            foreach (ModUnit unit in units.Where(u => DevMode || !u.IsDevOnly))
            {
                IReadOnlyList<BackupInfo> backups = _backups.For(unit.Guids);
                Mods.Add(new ModItem(unit, ToggleAsync)
                {
                    Backups = backups,
                    Update = FindUpdate(unit),
                    UpdatedThisSession = unit.State != ModState.DevScript &&
                        backups.Any(b => b.Reason == Backups.Replaced && b.TakenUtc >= _sessionStartUtc && b.Version != unit.Version),
                    RecentNotes = unit.Main is { } main ? NotesHistory.Recent(main.Guid, unit.Version) : null,
                    MissingInstall = unit.MissingGuids
                        .Select(g => Catalog.FirstOrDefault(c => c.Entry.Guid.Equals(g, StringComparison.OrdinalIgnoreCase)))
                        .FirstOrDefault(c => c != null),
                });
            }
            foreach ((BackupInfo copy, ModUnit unit) in KeptUninstalled(units))
                Mods.Add(new ModItem(unit, ToggleAsync) { KeptCopy = copy, Update = FindUpdate(unit) });
        }
        foreach (CatalogItem c in Catalog)
            c.InstalledVersion = _library?.FindByGuid(c.Entry.Guid)?.Version;

        Selected = Mods.FirstOrDefault(m => m.Unit.EntryName == keep) ?? Mods.FirstOrDefault();
        string? keepProfile = SelectedProfile?.Name;
        Profiles.Clear();
        foreach (Profile p in _profiles.All())
            Profiles.Add(p);
        SelectedProfile = Profiles.FirstOrDefault(p => p.Name == keepProfile) ?? Profiles.FirstOrDefault();

        RefreshModBackups();
        RaiseGuide();
        Raise(nameof(NeedsBepInEx));
        Raise(nameof(HasLoaderSwitch));
        Raise(nameof(LoaderEnabled));
        Raise(nameof(IsEmpty));
        Raise(nameof(UpdateSummary));
        Raise(nameof(HasUpdates));
    }

    private AvailableUpdate? FindUpdate(ModUnit unit) =>
        _lastUpdates.FirstOrDefault(u => u.Unit.Guids.Intersect(unit.Guids).Any() &&
                                         VersionText.IsNewer(u.Release.Version.ToString(), unit.Version));

    /// <summary>Uninstalled mods whose copy is kept, newest copy per mod, leaving out ones installed again.</summary>
    private List<(BackupInfo Copy, ModUnit Unit)> KeptUninstalled(IReadOnlyList<ModUnit> installed)
    {
        var have = new HashSet<string>(installed.SelectMany(u => u.Guids), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<(BackupInfo, ModUnit)>();
        foreach (BackupInfo b in _backups.All().Where(b => b.Reason == Backups.Uninstalled))
        {
            if (b.Guids.Length == 0 || b.Guids.Any(have.Contains) || !seen.Add(b.Guids[0]))
                continue;
            try
            {
                ModUnit unit = ModLibrary.ReadEntry(Backups.ContentPath(b), ModState.Uninstalled);
                if (DevMode || !unit.IsDevOnly)
                    list.Add((b, unit));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return list;
    }

    /// <summary>Notes mods that logged errors or warnings during the last game start.</summary>
    private void AddLogProblems(IReadOnlyList<ModUnit> units)
    {
        if (_game == null || !File.Exists(_game.LogFile))
            return;
        try
        {
            foreach ((ModUnit unit, (int errors, int warnings)) in LogScanner.CountByMod(LogScanner.Read(_game.LogFile), units))
            {
                if (errors > 0)
                    unit.Problems.Add($"{Plural(errors, "error")}{(warnings > 0 ? $" and {Plural(warnings, "warning")}" : "")} in the last game log. Copy bug report in Help includes them.");
            }
        }
        catch (IOException) { }

        static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";
    }

    private async Task SetLoaderAsync(bool enabled)
    {
        await Task.Yield();
        await RunAsync(enabled ? "Turning mods on" : "Turning mods off", () =>
        {
            BepInExSetup.SetLoaderEnabled(_game!, enabled);
            Status = enabled ? "Mods will load the next time you start the game."
                             : "The game will start without any mods. Your mods are still installed.";
            return Task.CompletedTask;
        }, changesFiles: true);
        Raise(nameof(LoaderEnabled));
    }

    // ---- Helpers ---------------------------------------------------------------------------

    /// <summary>Opens the settings editor for the selected mod, or the file itself when it has no settings to edit.</summary>
    private void EditSettings()
    {
        ModItem item = Selected!;
        string path = ConfigPath(item)!;
        Core.ModConfig.ConfigFile file;
        try
        {
            file = Core.ModConfig.ConfigFile.Load(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn(e.Message);
            return;
        }
        if (file.Entries.Count == 0)
        {
            if (DevMode)
                Shell.OpenFile(path);
            else if (Confirm($"{item.Name}'s settings file is empty or damaged. Reset it?\n\n" +
                             "The mod writes a fresh one with its default settings the next time you start the game. " +
                             "A copy of the old file is kept beside it as a .bak file."))
                ResetSettingsFile(item, path);
            return;
        }
        var display = Core.ModConfig.DisplayInfo.For(item.Unit.Path, item.Unit.IsFolder, item.Unit.Main!.Guid);
        bool hasModMenu = _library!.Units.Any(u => u.State == ModState.Enabled && u.Guids.Contains("com.alcar.mom.modmenu", StringComparer.OrdinalIgnoreCase));
        var window = new Views.SettingsWindow(item.Name, file, display, hasModMenu, DevMode) { Owner = Application.Current.MainWindow };
        if (window.ShowDialog() == true)
            Status = $"{item.Name} settings saved. They apply the next time you start the game.";
    }

    private void ResetSettingsFile(ModItem item, string path)
    {
        if (GameProcess.IsRunning())
        {
            Warn("Mind Over Magic is running. Close the game first, then try again.");
            return;
        }
        try
        {
            File.Copy(path, path + ".bak", overwrite: true);
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn(e.Message);
            return;
        }
        Status = $"{item.Name} settings reset. The mod makes a fresh settings file the next time you start the game.";
        Refresh();
    }

    private string? ConfigPath(ModItem item)
    {
        if (_game == null || item.Unit.Main == null)
            return null;
        if (item.Unit.Main.ConfigFileName is not { } name)
            return null;
        string path = Path.Combine(_game.Config, name);
        return File.Exists(path) ? path : null;
    }

    /// <summary>Runs one action with the busy flag set; file changes wait until the game is closed.</summary>
    private async Task RunAsync(string what, Func<Task> action, bool changesFiles)
    {
        if (changesFiles && GameProcess.IsRunning())
        {
            Warn("Mind Over Magic is running. Close the game first, then try again.");
            return;
        }
        IsBusy = true;
        Status = what + "...";
        try
        {
            await action();
            if (Status == what + "...")
                Status = "Done.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InstallException
                                      or HttpRequestException or InvalidOperationException or TaskCanceledException or InvalidDataException)
        {
            AppLog.Error($"{what} failed.", e);
            Status = $"{what} failed.";
            Warn(e.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Starts the game through Steam; first warns about mods that will load with problems.</summary>
    private void LaunchGame()
    {
        List<ModItem> trouble = LoaderEnabled
            ? Mods.Where(m => m.HasProblems && m.Unit.State is ModState.Enabled or ModState.DevScript).ToList()
            : [];
        if (trouble.Count > 0)
        {
            string heading = trouble.Count == 1 ? $"{trouble[0].Name} needs attention" : $"{trouble.Count} mods need attention";
            string body = string.Join("\n", trouble.Take(5).Select(m => $"• {m.Name}: {m.Problems[0]}")) +
                          (trouble.Count > 5 ? $"\n• and {trouble.Count - 5} more" : "") +
                          "\n\nThe game may still run fine. You can launch anyway, or look at them first.";
            int choice = Views.ChoiceDialog.Ask(heading, body, ["Launch anyway", "Show me", "Cancel"], destructive: false);
            if (choice == 1)
            {
                SelectedTab = 0;
                Selected = trouble[0];
            }
            if (choice != 0)
                return;
        }
        AppLog.Info("Launching the game.");
        GameProcess.LaunchThroughSteam();
    }

    private static bool Confirm(string question) => Views.ChoiceDialog.Confirm(question);

    private static void Warn(string message)
    {
        AppLog.Warning(message);
        Views.ChoiceDialog.Tell(message);
    }
}
