#if TEST_BUILD
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using ModManager.Core;
using ModManager.Core.Game;
using ModManager.Core.Testing;
using ModManager.Core.Updates;

namespace ModManager.App.ViewModels;

/// <summary>Where the Test lab keeps its own files. Test builds only.</summary>
internal static class TestLab
{
    private sealed record Config(string? GameFolder);

    public static string Root => AppPaths.DefaultRoot + "-testlab";
    public static string SnapshotFile => Path.Combine(Root, "test-game-snapshot.zip");
    private static string ConfigFile => Path.Combine(Root, "testlab.json");

    /// <summary>The fake game folder; by default dist\guide-test-game beside the build folders.</summary>
    public static string GameFolder
    {
        get
        {
            try
            {
                if (File.Exists(ConfigFile) && JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigFile))?.GameFolder is { } saved)
                    return saved;
            }
            catch (Exception e) when (e is IOException or JsonException) { }
            return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "guide-test-game"));
        }
        set
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(ConfigFile, JsonSerializer.Serialize(new Config(value)));
        }
    }

    /// <summary>Clears the first-time-user profile so it starts empty.</summary>
    public static void WipeFresh()
    {
        string folder = AppPaths.DefaultRoot + "-fresh";
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }
}

public sealed partial class MainViewModel
{
    private static readonly string[] BepInExFiles = ["winhttp.dll", "doorstop_config.ini", ".doorstop_version", "changelog.txt"];

    /// <summary>Test and fresh profiles start on the test game, never the real one.</summary>
    private void ApplyTestProfile()
    {
        if (App.Profile != null && _settings.GameFolder == null && GameInstall.LooksLikeGame(TestLab.GameFolder))
        {
            _settings.GameFolder = TestLab.GameFolder;
            _settings.Save(_paths);
        }
    }

    public string TestProfileText => App.Profile switch
    {
        "test" => "Test data: settings, mod backups and save backups are kept apart from your real ones, and the game folder starts as the test game. Launch game is off.",
        "fresh" => "First-time user: settings start empty every time this profile opens, pointed at the test game. Launch game is off.",
        _ => "Real data: the same settings, mod backups and game folder as normal use.",
    };

    public string TestDataFolderText => $"Data folder: {_paths.Root}";

    private Command? _restartReal, _restartTest, _restartFresh;
    public Command RestartRealCommand => _restartReal ??= new Command(() => RestartAs(null), () => App.Profile != null);
    public Command RestartTestCommand => _restartTest ??= new Command(() => RestartAs("test"), () => App.Profile != "test");
    public Command RestartFreshCommand => _restartFresh ??= new Command(() => RestartAs("fresh"), () => App.Profile != "fresh");

    private static void RestartAs(string? profile)
    {
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { Arguments = profile == null ? "" : $"--profile {profile}" });
        Application.Current.Shutdown();
    }

    // ---- Test game -----------------------------------------------------------------------------

    public string TestGameFolder
    {
        get => TestLab.GameFolder;
        set { TestLab.GameFolder = value.Trim(); Raise(); }
    }

    public string TestSnapshotText => File.Exists(TestLab.SnapshotFile)
        ? $"Snapshot saved {File.GetLastWriteTime(TestLab.SnapshotFile):MMM d, h:mm tt}."
        : "No snapshot yet.";

    private bool OnTestGame => _game != null && SameFolder(_game.Root, TestGameFolder);

    private Command? _useTestGame, _useRealGame, _saveSnapshot, _resetTestGame, _removeTestBepInEx, _openTestGame;
    public Command UseTestGameCommand => _useTestGame ??= new Command(() =>
    {
        if (!GameInstall.LooksLikeGame(TestGameFolder))
        {
            Warn($"{TestGameFolder} doesn't look like a game folder (no mindovermagic.exe).");
            return;
        }
        SetGame(new GameInstall(TestGameFolder, GameLocator.BuildIdFor(TestGameFolder)));
        Status = "Now using the test game.";
    }, () => !IsBusy);

    public Command UseRealGameCommand => _useRealGame ??= new Command(() =>
    {
        if (!Confirm("Point the manager at your real game folder? Changes made here will then change your real mods."))
            return;
        SetGame(GameLocator.Find(SteamPaths.Candidates()));
        Status = HasGame ? "Now using the real game." : "The real game wasn't found.";
    }, () => !IsBusy);

    public Command SaveSnapshotCommand => _saveSnapshot ??= new Command(() =>
    {
        if (File.Exists(TestLab.SnapshotFile) && !Confirm("Replace the saved snapshot with the test game as it is now?"))
            return;
        SaveTestSnapshot();
    }, () => Directory.Exists(TestGameFolder));

    public Command ResetTestGameCommand => _resetTestGame ??= new Command(() =>
    {
        if (!File.Exists(TestLab.SnapshotFile))
        {
            Warn("There is no snapshot yet. Click Save snapshot first.");
            return;
        }
        if (!Confirm($"Put the test game back to the snapshot?\n\n{TestGameFolder}\n\nEverything in that folder is replaced."))
            return;
        try
        {
            foreach (string dir in Directory.EnumerateDirectories(TestGameFolder))
                Directory.Delete(dir, recursive: true);
            foreach (string file in Directory.EnumerateFiles(TestGameFolder))
                File.Delete(file);
            ZipFile.ExtractToDirectory(TestLab.SnapshotFile, TestGameFolder);
            Status = "The test game is back to the snapshot.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Warn(e.Message);
        }
        Refresh();
    }, () => Directory.Exists(TestGameFolder) && !IsBusy);

    public Command RemoveTestBepInExCommand => _removeTestBepInEx ??= new Command(() =>
    {
        if (!OnTestGame)
        {
            Warn("Switch to the test game first. This never touches the real game.");
            return;
        }
        if (!Confirm("Remove BepInEx and every mod from the test game, to try the first-time setup? Reset test game brings them back."))
            return;
        try
        {
            string bepInEx = Path.Combine(TestGameFolder, "BepInEx");
            if (Directory.Exists(bepInEx))
                Directory.Delete(bepInEx, recursive: true);
            foreach (string name in BepInExFiles)
                File.Delete(Path.Combine(TestGameFolder, name));
            Status = "BepInEx removed from the test game.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn(e.Message);
        }
        Refresh();
    }, () => !IsBusy);

    public Command OpenTestGameCommand => _openTestGame ??= new Command(() => Shell.Reveal(TestGameFolder), () => Directory.Exists(TestGameFolder));

    /// <summary>Takes the first snapshot of the test game automatically.</summary>
    public void EnsureTestSnapshot()
    {
        if (!File.Exists(TestLab.SnapshotFile) && GameInstall.LooksLikeGame(TestGameFolder))
            SaveTestSnapshot();
    }

    private void SaveTestSnapshot()
    {
        try
        {
            Directory.CreateDirectory(TestLab.Root);
            string temp = TestLab.SnapshotFile + ".tmp";
            File.Delete(temp);
            ZipFile.CreateFromDirectory(TestGameFolder, temp);
            File.Move(temp, TestLab.SnapshotFile, overwrite: true);
            Status = "Snapshot of the test game saved.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn(e.Message);
        }
        Raise(nameof(TestSnapshotText));
    }

    // ---- Pretend states ------------------------------------------------------------------------

    public bool PretendGameRunning
    {
        get => TestSwitches.GameRunning;
        set { TestSwitches.GameRunning = value; Raise(); }
    }

    public bool PretendRateLimited
    {
        get => TestSwitches.RateLimited;
        set { TestSwitches.RateLimited = value; Raise(); }
    }

    public bool PretendNoReleases
    {
        get => TestSwitches.NoReleases;
        set { TestSwitches.NoReleases = value; Raise(); }
    }

    private Command? _pretendGameUpdated, _pretendSelfUpdate, _clearPretend;
    public Command PretendGameUpdatedCommand => _pretendGameUpdated ??= new Command(() => GameUpdated = true);

    public Command PretendSelfUpdateCommand => _pretendSelfUpdate ??= new Command(() =>
    {
        _selfUpdate = new ReleaseInfo(new Version(9, 9, 9), AppInfo.LandingUrl, null, null, "Pretend release for testing.");
        RaiseSelfUpdate();
    });

    public Command ClearPretendCommand => _clearPretend ??= new Command(() =>
    {
        PretendGameRunning = PretendRateLimited = PretendNoReleases = false;
        GameUpdated = false;
        _selfUpdate = null;
        RaiseSelfUpdate();
        Status = "Pretend states cleared.";
    });

    private void RaiseSelfUpdate()
    {
        Raise(nameof(HasSelfUpdate));
        Raise(nameof(SelfUpdateText));
        Raise(nameof(SelfStatusText));
    }
}
#endif
