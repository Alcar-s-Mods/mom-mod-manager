using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using ModManager.Core.BepInEx;
using ModManager.Core.Mods;
using ModManager.Core.Updates;

namespace ModManager.App.ViewModels;

/// <summary>BepInEx card and the manager's own updates.</summary>
public sealed partial class MainViewModel
{
    private const string BepInExPage = "https://github.com/BepInEx/BepInEx";
    private string? _bepInExLatest;
    private ReleaseInfo? _selfUpdate;
    private bool _selfChecked;

    public string BepInExCardText
    {
        get
        {
            if (_game == null)
                return "Choose the game folder first.";
            BepInExStatus s = BepInExSetup.Status(_game);
            string installed = s.Installed ? $"Installed: {s.Version ?? "unknown version"}" : "Not installed";
            string tested = $"{installed}   ·   Installs: {BepInExSetup.Tested.Version}";
            return _bepInExLatest != null && VersionText.IsNewer(_bepInExLatest, BepInExSetup.Tested.Version)
                ? $"{tested}   ·   Newer on GitHub: {_bepInExLatest}, not tested yet"
                : tested;
        }
    }

    public bool BepInExUpdateAvailable => _game != null && BepInExSetup.IsUpdate(BepInExSetup.Status(_game), BepInExSetup.Tested.Version);
    public string BepInExButtonText => NeedsBepInEx ? "Install" : "Update";

    public Command UpdateBepInExCommand => _updateBepInEx ??=
        new Command(() => InstallBepInExAsync(ask: false), () => HasGame && !IsBusy && (NeedsBepInEx || BepInExUpdateAvailable));
    private Command? _updateBepInEx;
    public Command OpenBepInExPageCommand { get; } = new(() => Shell.OpenUrl(BepInExPage));
    public Command OpenBepInExFolderCommand => _openBepInExFolder ??=
        new Command(() => Shell.Reveal(_game!.BepInEx), () => HasGame && Directory.Exists(_game!.BepInEx));
    private Command? _openBepInExFolder;

    private const string ScriptEnginePage = "https://github.com/BepInEx/BepInEx.Debug";
    public Command OpenScriptEnginePageCommand { get; } = new(() => Shell.OpenUrl(ScriptEnginePage));
    private ModUnit? ScriptEngineUnit => _library?.Units.FirstOrDefault(u => u.Guids.Any(ModUnit.DevToolGuids.Contains));
    public string ScriptEngineText => ScriptEngineUnit is { } se
        ? $"Installed: {(se.Version.Length > 0 ? "v" + se.Version : "unknown version")}" : "Not installed";

    public Command InstallScriptEngineCommand => _installScriptEngine ??= new Command(InstallScriptEngineAsync,
        () => HasGame && !IsBusy && !NeedsBepInEx && ScriptEngineUnit == null);
    private Command? _installScriptEngine;

    private async Task InstallScriptEngineAsync()
    {
        await RunAsync("Installing ScriptEngine", async () =>
        {
            (string version, string url, string sha256) = BepInExSetup.ScriptEngine;
            await WithDownloadAsync(url, sha256, zip => InstallZip(zip));
            Directory.CreateDirectory(Path.Combine(_game!.BepInEx, "scripts"));
            Status = $"ScriptEngine {version} installed. Put development builds (with their .pdb) in BepInEx\\scripts.";
        }, changesFiles: true);
        Refresh();
    }

    public Command CheckSelfCommand => _checkSelf ??= new Command(async () =>
    {
        Status = "Checking for a new Mod Manager...";
        await CheckSelfAsync();
        Status = SelfStatusText;
    }, () => AppInfo.GitHubUrl != null && !IsBusy);
    private Command? _checkSelf;

    public bool HasSelfUpdate => _selfUpdate != null;
    public string SelfUpdateText => _selfUpdate == null ? ""
        : $"Mod Manager {VersionText.Display(_selfUpdate.Version)} is available. You have {About.Version}.";
    public string SelfStatusText => AppInfo.GitHubUrl == null ? "Update checks start once the manager is published."
        : _selfUpdate != null ? SelfUpdateText
        : _selfChecked ? "The manager is up to date." : "Not checked yet.";

    public Command OpenSelfReleaseCommand => _openSelfRelease ??=
        new Command(() => Shell.OpenUrl(_selfUpdate?.PageUrl), () => _selfUpdate?.PageUrl != null);
    private Command? _openSelfRelease;

    public Command OpenLandingCommand { get; } = new(() => Shell.OpenUrl(AppInfo.LandingUrl));

    public Command UpdateSelfCommand => _updateSelf ??= new Command(UpdateSelfAsync, () => _selfUpdate?.DownloadUrl != null && !IsBusy);
    private Command? _updateSelf;

    private async Task CheckSelfAsync()
    {
        if (AppInfo.GitHubUrl == null)
            return;
        try
        {
            _selfUpdate = await SelfUpdate.CheckAsync(_http, AppInfo.GitHubUrl, About.Version);
            _selfChecked = true;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or ArgumentException) { }
        Raise(nameof(HasSelfUpdate));
        Raise(nameof(SelfUpdateText));
        Raise(nameof(SelfStatusText));
    }

    private async Task CheckBepInExAsync()
    {
        try
        {
            _bepInExLatest = await BepInExSetup.LatestAsync(_http);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException) { }
        RaiseBepInEx();
    }

    private void RaiseBepInEx()
    {
        Raise(nameof(BepInExCardText));
        Raise(nameof(BepInExUpdateAvailable));
        Raise(nameof(BepInExButtonText));
        Raise(nameof(ScriptEngineText));
    }

    private async Task UpdateSelfAsync()
    {
        string? exe = Environment.ProcessPath;
        ReleaseInfo release = _selfUpdate!;
        if (exe == null || !Confirm($"Update to Mod Manager {VersionText.Display(release.Version)}? It restarts when done."))
            return;
        if (release.Sha256 == null)
        {
            Warn("This update has no published checksum, so the Mod Manager can't check it. Its download page was opened instead.");
            Shell.OpenUrl(release.PageUrl);
            return;
        }
        await RunAsync("Updating the Mod Manager", async () =>
        {
            string zip = Path.Combine(_paths.Downloads, "mod-manager-update.zip");
            Directory.CreateDirectory(_paths.Downloads);
            await _http.DownloadAsync(release.DownloadUrl!, zip, release.Sha256);
            SelfUpdate.Apply(zip, exe, _paths.Staging);
            File.Delete(zip);
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            Application.Current.Shutdown();
        }, changesFiles: false);
    }
}
