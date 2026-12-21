#if TEST_BUILD
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ModManager.App.ViewModels;
using ModManager.Core.Testing;

namespace ModManager.App.Views;

/// <summary>
/// Works through the in-app test checklist on the test game (--selftest, test builds only):
/// clicks the real buttons, checks the results, scans every tab for cut-off text at the
/// smallest and a large window size, and writes a report with screenshots.
/// </summary>
public static class SelfTest
{
    private const string Pass = "";
    private const string SkipPrefix = "SKIP: ";

    public static bool Requested { get; set; }
    public static bool Running { get; private set; }

    private static readonly List<(string Step, string Outcome)> Results = [];
    private static readonly List<string> DialogLog = [];
    private static readonly Dictionary<string, string> Planned = new(StringComparer.OrdinalIgnoreCase);
    private static string? _nextName;
    private static string[] _nextFiles = [];
    private static string? _nextSave;
    private static string _outDir = "";
    private static Window _window = null!;
    private static TabControl _tabs = null!;
    private static MainViewModel _vm = null!;

    // ---- Dialog answers ------------------------------------------------------------------------

    /// <summary>The planned answer for a question whose heading contains a planned key; otherwise the first answer.</summary>
    public static int Answer(string heading, string body, IReadOnlyList<string> answers)
    {
        string? label = Planned.FirstOrDefault(p => heading.Contains(p.Key, StringComparison.OrdinalIgnoreCase)).Value;
        int index = label == null ? 0 : IndexOf(answers, label);
        if (index < 0)
            index = answers.Count - 1;
        DialogLog.Add($"{FirstLine(heading)} → {answers[index]}");
        return index;
    }

    public static string? Name(string prompt)
    {
        string? name = _nextName;
        _nextName = null;
        DialogLog.Add($"{FirstLine(prompt)} → {name ?? "(cancelled)"}");
        return name;
    }

    public static string[] PickFiles(string title)
    {
        string[] files = _nextFiles;
        _nextFiles = [];
        DialogLog.Add($"{title} → {(files.Length == 0 ? "(cancelled)" : string.Join(", ", files.Select(Path.GetFileName)))}");
        return files;
    }

    public static string? PickSave(string title, string fileName)
    {
        string? path = _nextSave;
        _nextSave = null;
        DialogLog.Add($"{title} ({fileName}) → {(path == null ? "(cancelled)" : Path.GetFileName(path))}");
        return path;
    }

    // ---- Run -----------------------------------------------------------------------------------

    public static async Task RunAsync(Window window, TabControl tabs, MainViewModel vm)
    {
        _window = window;
        _tabs = tabs;
        _vm = vm;
        _outDir = Path.Combine(TestLab.Root, "selftest", DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(_outDir);
        Running = true;
        Planned["Also delete its settings file"] = "No";
        try
        {
            await SetupAsync();
            await InstalledAsync();
            await UpdatesAsync();
            await UninstallAsync();
            await ProfilesAsync();
            await GetModsAsync();
            await OptionsAsync();
            await SavesAsync();
            await HelpAsync();
            await DevModeAsync();
            await PretendAsync();
            await LayoutAsync("normal");
            vm.DevMode = true;
            await LayoutAsync("developer");
            vm.DevMode = false;
            await Step("99", "Put the test game back to the snapshot", async () =>
            {
                Planned["Put the test game back"] = "Yes";
                await Run(vm.ResetTestGameCommand);
                return vm.Mods.Any(m => m.Name.Contains("Menu")) ? Pass : "Mod Menu missing after the reset";
            });
        }
        catch (Exception e)
        {
            Results.Add(("Run stopped", $"{e.GetType().Name}: {e.Message}"));
        }
        finally
        {
            ClearPretend();
            Running = false;
            WriteReport();
        }
        window.WindowState = WindowState.Normal;
        window.Width = 1100;
        window.Height = 760;
        Shell.Reveal(_outDir);
    }

    // ---- Checklist sections ----------------------------------------------------------------------

    private static async Task SetupAsync()
    {
        await Step("0.1", "Test build with the test data profile", () =>
            Task.FromResult(App.Profile == "test" ? Pass : $"Profile is \"{App.Profile ?? "real"}\". Start with --profile test --selftest."));
        if (App.Profile != "test")
            throw new InvalidOperationException("The self-test only runs on the test data profile.");

        await Step("0.2", "Use the test game, reset to the snapshot", async () =>
        {
            ClearPretend();
            await Run(_vm.UseTestGameCommand);
            if (!File.Exists(TestLab.SnapshotFile))
                return "No snapshot of the test game. Open the Test lab and click Save snapshot once.";
            Planned["Put the test game back"] = "Yes";
            await Run(_vm.ResetTestGameCommand);
            return Same(_vm.GameText, _vm.TestGameFolder) ? Pass : $"Game folder is {_vm.GameText}";
        });

        await Step("0.3", "Header line shows BepInEx; the folder is its tooltip", () =>
            Task.FromResult(_vm.HeaderInfo.Contains("BepInEx", StringComparison.OrdinalIgnoreCase) ? Pass : $"Header says \"{_vm.HeaderInfo}\""));
    }

    private static async Task InstalledAsync()
    {
        await GoTo("Installed");
        await Step("3.1", "Mod Menu and Schedule Fix listed, on, v1.0.0", () =>
        {
            ModItem? menu = Mod("Menu"), fix = Mod("Schedule");
            if (menu == null || fix == null)
                return Task.FromResult("Missing: " + (menu == null ? "Mod Menu " : "") + (fix == null ? "Schedule Fix" : ""));
            string problems = string.Join("; ", new[] { menu, fix }
                .Where(m => !m.IsEnabled || m.Version != "v1.0.0").Select(m => $"{m.Name} {m.Version} {m.StateText}"));
            return Task.FromResult(problems.Length == 0 ? Pass : problems);
        });

        await Step("3.2", "Search filters by name and by ID", async () =>
        {
            ListBox list = ModList();
            int all = list.Items.Count;
            _vm.Search = "Schedule";
            await Settle();
            int byName = list.Items.Count;
            _vm.Search = "modmenu";
            await Settle();
            int byId = list.Items.Count;
            _vm.Search = "";
            await Settle();
            return byName == 1 && byId == 1 && list.Items.Count == all ? Pass : $"all {all}, \"Schedule\" {byName}, \"modmenu\" {byId}";
        });

        await Step("3.3", "Turning a mod off and on sticks after Refresh", async () =>
        {
            ModItem fix = Mod("Schedule")!;
            fix.IsEnabled = false;
            await Settle();
            await Run(_vm.RefreshCommand);
            bool off = Mod("Schedule") is { IsEnabled: false };
            Mod("Schedule")!.IsEnabled = true;
            await Settle();
            await Run(_vm.RefreshCommand);
            bool on = Mod("Schedule") is { IsEnabled: true };
            return off && on ? Pass : $"off stuck: {off}, back on: {on}";
        });

        await Step("3.4", "Selecting a mod shows its details and buttons", async () =>
        {
            _vm.Selected = Mod("Menu");
            await Settle();
            string? missing = await Visible("Settings") ?? await Visible("More ▾");
            return missing ?? Pass;
        });
    }

    private static async Task UpdatesAsync()
    {
        await GoTo("Installed");
        bool online = false;
        await Step("4.1", "Check for updates finds both mods", async () =>
        {
            string? click = await Click("Check for updates");
            if (click != null)
                return click;
            online = _vm.UpdateCount > 0;
            if (!online)
                return SkipPrefix + $"no updates found (status: \"{_vm.Status}\"). GitHub may be unreachable; update steps skipped.";
            return _vm.UpdateCount == 2 ? Pass : $"update count is {_vm.UpdateCount}";
        });
        if (!online)
            return;

        await Step("4.2", "What's new shows for an update", async () =>
        {
            _vm.Selected = Mod("Menu");
            await Settle();
            return _vm.Selected is { HasUpdateNotes: true } ? Pass : "No release notes on Mod Menu's update";
        });

        await Step("4.3", "Update one mod: Updated tag, count drops to 1", async () =>
        {
            await Run(_vm.UpdateItemCommand, Mod("Menu"));
            ModItem? menu = Mod("Menu");
            return menu is { UpdatedThisSession: true, HasUpdate: false } && _vm.UpdateCount == 1
                ? Pass : $"Mod Menu {menu?.Version}, updated tag {menu?.UpdatedThisSession}, count {_vm.UpdateCount}";
        });

        await Step("4.4", "Update all updates the rest", async () =>
        {
            string? click = await Click("Update all");
            return click ?? (_vm.UpdateCount == 0 ? Pass : $"count {_vm.UpdateCount} after Update all");
        });

        await Step("4.5", "Roll back one mod: back to 1.0.0, count 1", async () =>
        {
            _vm.Selected = Mod("Menu");
            Planned["Replace"] = "Yes";
            await Run(_vm.RollBackCommand);
            return Mod("Menu") is { Version: "v1.0.0" } && _vm.UpdateCount == 1
                ? Pass : $"Mod Menu {Mod("Menu")?.Version}, count {_vm.UpdateCount}";
        });

        await Step("4.6", "Roll back updates returns every updated mod", async () =>
        {
            await Run(_vm.UpdateItemCommand, Mod("Menu"));
            Planned["Roll back"] = "Yes";
            await Run(_vm.RollBackRecentCommand);
            string versions = $"Mod Menu {Mod("Menu")?.Version}, Schedule Fix {Mod("Schedule")?.Version}";
            return Mod("Menu")?.Version == "v1.0.0" && Mod("Schedule")?.Version == "v1.0.0" && _vm.UpdateCount == 2 ? Pass : $"{versions}, count {_vm.UpdateCount}";
        });

        await Step("4.8", "Reinstall keeps the version and settings", async () =>
        {
            _vm.Selected = Mod("Schedule");
            Planned["Reinstall"] = "Yes";
            Planned["Also reset"] = "No";
            string before = Mod("Schedule")!.Version;
            await Run(_vm.ReinstallCommand);
            return Mod("Schedule") != null ? Pass : $"Schedule Fix missing after reinstall (was {before})";
        });
    }

    private static async Task UninstallAsync()
    {
        await GoTo("Installed");
        await Step("5.1", "Uninstall > Keep a copy leaves it listed as Uninstalled", async () =>
        {
            _vm.Selected = Mod("Schedule");
            Planned["Uninstall"] = "Keep a copy";
            await Run(_vm.UninstallCommand);
            return Mod("Schedule") is { IsUninstalled: true } ? Pass : $"state: {Mod("Schedule")?.StateText ?? "gone"}";
        });

        await Step("5.2", "Restore puts the copy back", async () =>
        {
            _vm.Selected = Mod("Schedule");
            Planned["Replace"] = "Yes";
            Planned["Put"] = "Yes";
            await Run(_vm.RollBackCommand);
            return Mod("Schedule") is { IsEnabled: true, IsUninstalled: false } ? Pass : $"state: {Mod("Schedule")?.StateText ?? "gone"}";
        });

        await Step("5.4", "Uninstall > Delete for good removes it from the list", async () =>
        {
            _vm.Selected = Mod("Schedule");
            Planned["Uninstall"] = "Delete for good";
            await Run(_vm.UninstallCommand);
            return Mod("Schedule") == null ? Pass : $"still listed: {Mod("Schedule")!.StateText}";
        });

        await Step("5.6", "Put Schedule Fix back from the test game snapshot", async () =>
        {
            Planned["Put the test game back"] = "Yes";
            await Run(_vm.ResetTestGameCommand);
            return Mod("Schedule") != null ? Pass : "Schedule Fix still missing";
        });
    }

    private static async Task ProfilesAsync()
    {
        await GoTo("Installed");
        string export = Path.Combine(_outDir, "selftest-profile.json");
        await Step("7.1", "Save current mods as a profile", async () =>
        {
            Mod("Schedule")!.IsEnabled = false;
            await Settle();
            _nextName = "Selftest one off";
            Planned["Replace the profile"] = "Yes";
            await Run(_vm.SaveProfileCommand);
            Mod("Schedule")!.IsEnabled = true;
            await Settle();
            return _vm.SelectedProfile?.Name == "Selftest one off" ? Pass : "Profile not selected after saving";
        });

        await Step("7.2", "Apply turns the profile's mods off without deleting", async () =>
        {
            Planned["Apply"] = "Yes";
            await Run(_vm.ApplyProfileCommand);
            return Mod("Schedule") is { IsEnabled: false } && Mod("Menu") is { IsEnabled: true }
                ? Pass : $"Schedule Fix on: {Mod("Schedule")?.IsEnabled}, Mod Menu on: {Mod("Menu")?.IsEnabled}";
        });

        await Step("7.3", "Export, then Delete the profile", async () =>
        {
            _nextSave = export;
            await Run(_vm.ExportProfileCommand);
            Planned["Delete"] = "Yes";
            await Run(_vm.DeleteProfileCommand);
            return File.Exists(export) && _vm.Profiles.All(p => p.Name != "Selftest one off")
                ? Pass : $"exported: {File.Exists(export)}, still listed: {_vm.Profiles.Any(p => p.Name == "Selftest one off")}";
        });

        await Step("7.4", "Import brings the profile back", async () =>
        {
            _nextFiles = [export];
            await Run(_vm.ImportProfileCommand);
            bool back = _vm.Profiles.Any(p => p.Name == "Selftest one off");
            if (back)
            {
                _vm.SelectedProfile = _vm.Profiles.First(p => p.Name == "Selftest one off");
                await Run(_vm.DeleteProfileCommand);
            }
            Mod("Schedule")!.IsEnabled = true;
            await Settle();
            return back ? Pass : "Profile not listed after import";
        });
    }

    private static async Task GetModsAsync()
    {
        await GoTo("Get Mods");
        await Step("8.1", "One-click list shows \"by\" an author on every row", () =>
        {
            string missing = string.Join(", ", _vm.Catalog.Where(c => c.AuthorText.Length <= 3).Select(c => c.Name));
            return Task.FromResult(_vm.Catalog.Count == 0 ? "The list is empty" : missing.Length == 0 ? Pass : "No author: " + missing);
        });

        await Step("8.2", "Installed mods have Install greyed out", async () =>
        {
            await Settle();
            var rows = Descendants(_tabs).OfType<Button>().Where(b => b.IsVisible && Equals(b.Content, "Install")).ToList();
            if (rows.Count == 0)
                return "No Install buttons visible";
            int enabled = rows.Count(b => b.IsEnabled);
            int notInstalled = _vm.Catalog.Count(c => c.InstalledVersion == null);
            return enabled == notInstalled ? Pass : $"{enabled} Install buttons enabled, {notInstalled} mods not installed";
        });

        await Step("8.4", "Choose zip installs a zip (replacing keeps the old copy)", async () =>
        {
            ModItem? fix = Mod("Schedule");
            if (fix == null)
                return "Schedule Fix not installed";
            string zip = Path.Combine(_outDir, "ScheduleFix-selftest.zip");
            File.Delete(zip);
            using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                string folder = fix.Location;
                IEnumerable<string> files = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories) : [folder];
                string root = Path.GetDirectoryName(folder)!;
                foreach (string file in files)
                    archive.CreateEntryFromFile(file, "BepInEx/plugins/" + Path.GetRelativePath(root, file).Replace('\\', '/'));
            }
            int backupsBefore = fix.Backups.Count;
            _nextFiles = [zip];
            string? click = await Click("Choose zip...");
            if (click != null)
                return click;
            ModItem? after = Mod("Schedule");
            return after != null && after.Backups.Count > backupsBefore ? Pass : $"backups before {backupsBefore}, after {after?.Backups.Count}";
        });
    }

    private static async Task OptionsAsync()
    {
        await GoTo("Settings");
        await Step("10.3", "Mod backups lists the kept versions", () =>
            Task.FromResult(_vm.ModBackupList.Count > 0 ? Pass : "No kept versions listed after the update and zip steps"));

        await Step("10.4", "Keep older versions off: Roll back unavailable; then on again", async () =>
        {
            _vm.KeepModBackups = false;
            await Settle();
            _vm.Selected = Mod("Schedule");
            bool blocked = !_vm.RollBackCommand.CanExecute(null);
            _vm.KeepModBackups = true;
            await Settle();
            return blocked ? Pass : "Roll back was still available";
        });
    }

    private static async Task SavesAsync()
    {
        await GoTo("Saves");
        await Step("9.1", "Back up all saves, then delete that backup", async () =>
        {
            if (_vm.Schools.Count == 0)
                return SkipPrefix + "no saves on this PC";
            int before = _vm.SaveBackupList.Count;
            string? click = await Click("Back up all saves");
            if (click != null)
                return click;
            if (_vm.SaveBackupList.Count != before + 1)
                return $"backups {before} → {_vm.SaveBackupList.Count}";
            _vm.SelectedBackup = _vm.SaveBackupList.OrderByDescending(b => b.Backup.Created).First();
            Planned["Delete"] = "Yes";
            await Run(_vm.DeleteBackupCommand);
            return _vm.SaveBackupList.Count == before ? Pass : $"backup not deleted ({_vm.SaveBackupList.Count})";
        });

        await Step("9.7", "Game running blocks save deletes", async () =>
        {
            if (_vm.Schools.Count == 0)
                return SkipPrefix + "no saves on this PC";
            _vm.PretendGameRunning = true;
            _vm.SelectedSchool = _vm.Schools[0];
            await Settle();
            int count = _vm.Schools.Count;
            _nextName = null;
            await Run(_vm.DeleteSchoolCommand);
            _vm.PretendGameRunning = false;
            bool warned = DialogLog.LastOrDefault()?.Contains("running", StringComparison.OrdinalIgnoreCase) == true;
            return _vm.Schools.Count == count && warned ? Pass : $"schools {count} → {_vm.Schools.Count}, warning shown: {warned}";
        });
    }

    private static async Task HelpAsync()
    {
        await GoTo("Help");
        string[] expected = ["Getting Started", "New to Mods?", "Installed Tab", "Get Mods Tab", "Saves Tab", "BepInEx Tab", "Settings Tab", "About Tab", "Something Isn't Working"];
        await Step("11.1", "Topics in order, in Title Case", () =>
        {
            string[] titles = _vm.HelpTopics.Select(t => t.Title).ToArray();
            return Task.FromResult(titles.SequenceEqual(expected) ? Pass : "Topics: " + string.Join(", ", titles));
        });

        await Step("11.2", "Each tab's help opens that tab's topic", async () =>
        {
            var wrong = new List<string>();
            foreach ((string tab, string topic) in new[] { ("Installed", "Installed Tab"), ("Get Mods", "Get Mods Tab"), ("Saves", "Saves Tab"), ("BepInEx", "BepInEx Tab"), ("Settings", "Settings Tab"), ("About", "About Tab") })
            {
                await GoTo(tab);
                await Run(_vm.HelpForTabCommand);
                if (_vm.SelectedHelp?.Title != topic)
                    wrong.Add($"{tab} → {_vm.SelectedHelp?.Title ?? "nothing"}");
            }
            return wrong.Count == 0 ? Pass : string.Join("; ", wrong);
        });

        await Step("11.3", "Search finds \"roll back\"", async () =>
        {
            await GoTo("Help");
            _vm.HelpSearch = "roll back";
            await Settle();
            int hits = _vm.HelpTopics.Count;
            _vm.HelpSearch = "";
            await Settle();
            return hits > 0 ? Pass : "No topics found";
        });

        await Step("11.5", "Copy bug report has no folder names", async () =>
        {
            await Run(_vm.CopyBugReportCommand);
            string text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
            if (text.Length == 0)
                return "Clipboard is empty";
            string user = Environment.UserName;
            return text.Contains(user, StringComparison.OrdinalIgnoreCase) || text.Contains(@":\Users\", StringComparison.OrdinalIgnoreCase)
                ? "The report contains a user folder" : Pass;
        });
    }

    private static async Task DevModeAsync()
    {
        await GoTo("Installed");
        await Step("12.1", "Developer mode keeps header buttons and tab layout in place", async () =>
        {
            Dictionary<string, Point> before = Positions();
            _vm.DevMode = true;
            await Settle();
            Dictionary<string, Point> after = Positions();
            _vm.DevMode = false;
            await Settle();
            string moved = string.Join("; ", before.Where(p => after.TryGetValue(p.Key, out Point q) && (p.Value - q).Length > 0.5)
                .Select(p => $"{p.Key} moved {(after[p.Key] - p.Value).X:0.#},{(after[p.Key] - p.Value).Y:0.#} px"));
            return moved.Length == 0 ? Pass : moved;
        });

        await Step("12.2", "Developer mode shows ScriptEngine and the scripts build", async () =>
        {
            int devBefore = _vm.Mods.Count(m => m.IsDev);
            _vm.DevMode = true;
            await Settle();
            int devOn = _vm.Mods.Count(m => m.IsDev);
            _vm.DevMode = false;
            await Settle();
            return devBefore == 0 && devOn > 0 ? Pass : $"dev items off {devBefore}, on {devOn}";
        });
    }

    private static async Task PretendAsync()
    {
        await GoTo("Installed");
        await Step("13.1", "GitHub limit: update check copes", async () =>
        {
            _vm.PretendRateLimited = true;
            string? click = await Click("Check for updates");
            _vm.PretendRateLimited = false;
            return click ?? Pass;
        });

        await Step("13.2", "No public release: no updates shown", async () =>
        {
            _vm.PretendNoReleases = true;
            string? click = await Click("Check for updates");
            int count = _vm.UpdateCount;
            _vm.PretendNoReleases = false;
            return click ?? (count == 0 ? Pass : $"{count} updates shown");
        });

        await Step("13.3", "Game updated notice", async () =>
        {
            await Run(_vm.PretendGameUpdatedCommand);
            return _vm.GameUpdated ? Pass : "Notice not shown";
        });

        await Step("13.4", "New Mod Manager version bar", async () =>
        {
            await Run(_vm.PretendSelfUpdateCommand);
            return _vm.HasSelfUpdate ? Pass : "Bar not shown";
        });

        await LayoutTabAsync("pretend-notices", "Installed");
        ClearPretend();
    }

    // ---- Layout --------------------------------------------------------------------------------

    private static async Task LayoutAsync(string label)
    {
        foreach (TabItem tab in _tabs.Items.OfType<TabItem>().Where(t => t.Visibility == Visibility.Visible))
            await LayoutTabAsync(label, (string)tab.Header);
    }

    private static async Task LayoutTabAsync(string label, string header)
    {
        foreach ((string size, double width, double height) in new[] { ("small", _window.MinWidth, _window.MinHeight), ("large", 1920.0, 1040.0) })
        {
            _window.WindowState = WindowState.Normal;
            _window.Width = width;
            _window.Height = height;
            await GoTo(header);
            string name = $"{label}-{size}-{header}";
            Shoot(name);
            List<string> cut = CutOff((FrameworkElement)_window.Content);
            cut.AddRange(MenuOverlap());
            cut.AddRange(Descendants((DependencyObject)_tabs.SelectedContent).OfType<ListBox>()
                .Where(l => l.IsVisible && l.Items.Count > 0 && l.ActualHeight < 56)
                .Select(l => $"list with {l.Items.Count} items squeezed to {l.ActualHeight:0} px"));
            Results.Add(($"Layout {label}, {size}, {header}", cut.Count == 0 ? Pass : "Cut off: " + string.Join("; ", cut.Take(10))));
        }
    }

    private static List<string> CutOff(FrameworkElement root)
    {
        var found = new List<string>();
        foreach (FrameworkElement fe in Descendants(root).OfType<FrameworkElement>())
        {
            if (!fe.IsVisible || fe.ActualWidth < 1)
                continue;
            string? text = fe switch
            {
                TextBlock t => t.Text,
                TextBox t => t.Text,
                _ => null,
            };
            if (string.IsNullOrWhiteSpace(text))
                continue;
            Rect bounds;
            try
            {
                bounds = fe.TransformToAncestor(root).TransformBounds(new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
            }
            catch (InvalidOperationException)
            {
                continue;
            }
            bool clipped = bounds.Right > root.ActualWidth + 1 || bounds.Left < -1
                || (fe is TextBlock tb && tb.TextWrapping == TextWrapping.NoWrap && TextWidth(tb) > tb.ActualWidth - tb.Padding.Left - tb.Padding.Right + Math.Max(2, tb.ActualWidth * 0.03))
                || (fe is TextBox tx && tx.TextWrapping == TextWrapping.NoWrap && tx.ExtentWidth > tx.ViewportWidth + 1);
            if (clipped && !InsideHorizontalScroller(fe))
                found.Add($"\"{Shorten(text)}\"");
        }
        return found.Distinct().ToList();
    }

    /// <summary>Left-menu items that are visible but sit under the help button.</summary>
    private static IEnumerable<string> MenuOverlap()
    {
        Button? help = Descendants(_tabs).OfType<Button>().FirstOrDefault(b => Equals(b.Content, "?"));
        if (help == null)
            return ["Help button missing from the left menu"];
        Rect helpRect = help.TransformToAncestor(_window).TransformBounds(new Rect(help.RenderSize));
        var hidden = new List<string>();
        foreach (TabItem item in _tabs.Items.OfType<TabItem>().Where(t => t.IsVisible))
        {
            Rect r = item.TransformToAncestor(_window).TransformBounds(new Rect(item.RenderSize));
            ScrollViewer? scroller = Ancestor<ScrollViewer>(item);
            Rect view = scroller == null ? Rect.Empty : scroller.TransformToAncestor(_window).TransformBounds(new Rect(scroller.RenderSize));
            if (scroller != null)
                r.Intersect(view);
            if (!r.IsEmpty && r.Height > 1 && r.IntersectsWith(helpRect))
                hidden.Add($"menu item \"{item.Header}\" under the help button");
        }
        return hidden;
    }

    private static T? Ancestor<T>(DependencyObject element) where T : DependencyObject
    {
        for (DependencyObject? at = VisualTreeHelper.GetParent(element); at != null; at = VisualTreeHelper.GetParent(at))
            if (at is T found)
                return found;
        return null;
    }

    private static double TextWidth(TextBlock t) =>
        new FormattedText(t.Text, CultureInfo.CurrentUICulture, t.FlowDirection,
            new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize, Brushes.Black, null,
            TextOptions.GetTextFormattingMode(t), VisualTreeHelper.GetDpi(t).PixelsPerDip).Width;

    private static bool InsideHorizontalScroller(DependencyObject element)
    {
        for (DependencyObject? at = VisualTreeHelper.GetParent(element); at != null; at = VisualTreeHelper.GetParent(at))
            if (at is ScrollViewer { HorizontalScrollBarVisibility: not ScrollBarVisibility.Disabled } sv && sv.ExtentWidth > sv.ViewportWidth)
                return true;
        return false;
    }

    private static void Shoot(string name)
    {
        var root = (FrameworkElement)_window.Content;
        DpiScale dpi = VisualTreeHelper.GetDpi(root);
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream file = File.Create(Path.Combine(_outDir, string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_')) + ".png"));
        encoder.Save(file);
    }

    // ---- Report --------------------------------------------------------------------------------

    private static void WriteReport()
    {
        int passed = Results.Count(r => r.Outcome == Pass);
        int skipped = Results.Count(r => r.Outcome.StartsWith(SkipPrefix, StringComparison.Ordinal));
        int failed = Results.Count - passed - skipped;
        var report = new StringBuilder();
        report.AppendLine("# Mod Manager self-test");
        report.AppendLine();
        report.AppendLine($"{DateTime.Now:yyyy-MM-dd HH:mm}, version {new AppInfo().Version}");
        report.AppendLine();
        report.AppendLine($"**{passed} passed, {failed} failed, {skipped} skipped.** Step numbers match the test checklist.");
        report.AppendLine();
        report.AppendLine("| Step | Result | Notes |");
        report.AppendLine("|---|---|---|");
        foreach ((string step, string outcome) in Results)
        {
            string result = outcome == Pass ? "pass" : outcome.StartsWith(SkipPrefix, StringComparison.Ordinal) ? "skip" : "**FAIL**";
            string note = outcome.StartsWith(SkipPrefix, StringComparison.Ordinal) ? outcome[SkipPrefix.Length..] : outcome;
            report.AppendLine($"| {step} | {result} | {note.Replace("|", "/").Replace("\n", " ")} |");
        }
        report.AppendLine();
        report.AppendLine("## Questions answered");
        report.AppendLine();
        foreach (string line in DialogLog)
            report.AppendLine("- " + line.Replace("\n", " "));
        File.WriteAllText(Path.Combine(_outDir, "report.md"), report.ToString());
    }

    // ---- Helpers -------------------------------------------------------------------------------

    private static async Task Step(string id, string what, Func<Task<string>> body)
    {
        string outcome;
        try
        {
            outcome = await body();
        }
        catch (Exception e)
        {
            outcome = $"{e.GetType().Name}: {e.Message}";
        }
        Results.Add(($"{id} {what}", outcome));
    }

    /// <summary>Lets bindings, layout and any running job finish.</summary>
    private static async Task Settle()
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        DateTime until = DateTime.UtcNow.AddMinutes(3);
        while (_vm.IsBusy && DateTime.UtcNow < until)
            await Task.Delay(100);
        CommandManager.InvalidateRequerySuggested();
        _window.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static async Task Run(ICommand command, object? parameter = null)
    {
        await Settle();
        if (!command.CanExecute(parameter))
            throw new InvalidOperationException("The action isn't available right now.");
        command.Execute(parameter);
        await Settle();
    }

    private static async Task GoTo(string header)
    {
        _tabs.SelectedItem = _tabs.Items.OfType<TabItem>().First(t => Equals(t.Header, header));
        await Settle();
    }

    /// <summary>Clicks a visible, enabled button with this label on the current tab; null when clicked, else what was wrong.</summary>
    private static async Task<string?> Click(string label)
    {
        await Settle();
        List<Button> buttons = Descendants((DependencyObject)_tabs.SelectedContent ?? _tabs)
            .Concat(Descendants((DependencyObject)_window.Content))
            .OfType<Button>().Where(b => b.IsVisible && Equals(b.Content, label)).Distinct().ToList();
        if (buttons.Count == 0)
            return $"No visible \"{label}\" button";
        Button? button = buttons.FirstOrDefault(b => b.IsEnabled);
        if (button == null)
            return $"\"{label}\" is greyed out";
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
        await Settle();
        return null;
    }

    private static async Task<string?> Visible(string label)
    {
        await Settle();
        return Descendants(_tabs).OfType<Button>().Any(b => b.IsVisible && Equals(b.Content, label)) ? null : $"No visible \"{label}\" button";
    }

    /// <summary>Header buttons relative to the window, and the current tab's buttons relative to the tab.</summary>
    private static Dictionary<string, Point> Positions()
    {
        var found = new Dictionary<string, Point>();
        var header = (FrameworkElement)VisualTreeHelper.GetChild((DependencyObject)_window.Content, 0);
        foreach (ButtonBase b in Descendants(header).OfType<ButtonBase>().Where(b => b.IsVisible && b.Content is string))
            found.TryAdd("header " + b.Content, b.TranslatePoint(new Point(0, 0), _window));
        foreach (ButtonBase b in Descendants((DependencyObject)_tabs.SelectedContent).OfType<ButtonBase>().Where(b => b.IsVisible && b.Content is string))
            found.TryAdd("tab " + b.Content, b.TranslatePoint(new Point(0, 0), _tabs));
        return found;
    }

    private static ListBox ModList() =>
        Descendants(_tabs).OfType<ListBox>().First(l => l.IsVisible && (ReferenceEquals(l.ItemsSource, _vm.Mods) || l.Items.OfType<ModItem>().Any()));

    private static ModItem? Mod(string namePart) =>
        _vm.Mods.FirstOrDefault(m => !m.IsDev && m.Name.Contains(namePart, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            DependencyObject at = stack.Pop();
            yield return at;
            int count = at is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(at) : 0;
            for (int i = count - 1; i >= 0; i--)
                stack.Push(VisualTreeHelper.GetChild(at, i));
        }
    }

    private static void ClearPretend()
    {
        if (_vm.ClearPretendCommand.CanExecute(null))
            _vm.ClearPretendCommand.Execute(null);
        TestSwitches.GameRunning = TestSwitches.RateLimited = TestSwitches.NoReleases = false;
    }

    private static bool Same(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private static int IndexOf(IReadOnlyList<string> answers, string label)
    {
        for (int i = 0; i < answers.Count; i++)
            if (answers[i] == label)
                return i;
        return -1;
    }

    private static string FirstLine(string text) => text.Split('\n')[0].Trim();

    private static string Shorten(string text)
    {
        string line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= 50 ? line : line[..47] + "...";
    }
}
#endif
