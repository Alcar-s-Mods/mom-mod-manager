using System.Collections.ObjectModel;

namespace ModManager.App.ViewModels;

/// <summary>One numbered step, one question and answer, or a section heading in a help topic.</summary>
public sealed record HelpStep(string Number, string Heading, string Text)
{
    public bool HasHeading => Heading.Length > 0;
    public bool IsQuestion => Number == QuestionMarker;
    public bool IsSection => Number.Length == 0 && Text.Length == 0;
    public bool IsNumbered => !IsQuestion && !IsSection;

    public const string QuestionMarker = "?";

    public static HelpStep Section(string heading) => new("", heading, "");
}

/// <summary>A button in a help topic that takes the reader to the place it describes.</summary>
public sealed record HelpAction(string Label, Command Command);

/// <summary>One topic of the Help tab.</summary>
public sealed record HelpTopic(string Id, string Title, string Summary, IReadOnlyList<HelpStep> Steps, IReadOnlyList<HelpAction> Actions, bool DeveloperOnly = false)
{
    public bool HasActions => Actions.Count > 0;

    public bool Matches(string search) =>
        search.Length == 0 ||
        Title.Contains(search, StringComparison.OrdinalIgnoreCase) ||
        Summary.Contains(search, StringComparison.OrdinalIgnoreCase) ||
        Steps.Any(s => s.Heading.Contains(search, StringComparison.OrdinalIgnoreCase) || s.Text.Contains(search, StringComparison.OrdinalIgnoreCase));
}

public sealed partial class MainViewModel
{
    private const int TabInstalled = 0, TabGetMods = 1, TabSaves = 2, TabBepInEx = 3, TabSettings = 4, TabHelp = 5, TabAbout = 6;

    private IReadOnlyList<HelpTopic>? _allHelp;
    private IReadOnlyList<HelpTopic> AllHelp => _allHelp ??= BuildHelp();

    public ObservableCollection<HelpTopic> HelpTopics { get; } = [];

    private HelpTopic? _selectedHelp;
    public HelpTopic? SelectedHelp
    {
        get => _selectedHelp;
        set { if (Set(ref _selectedHelp, value)) Raise(nameof(HasSelectedHelp)); }
    }
    public bool HasSelectedHelp => _selectedHelp != null;

    private string _helpSearch = "";
    public string HelpSearch
    {
        get => _helpSearch;
        set { if (Set(ref _helpSearch, value ?? "")) FilterHelp(); }
    }
    public bool NoHelpMatches => HelpTopics.Count == 0;

    /// <summary>Opens the help topic for the tab that is showing (the "?" button and F1).</summary>
    public Command HelpForTabCommand => _helpForTab ??= new Command(() =>
    {
        string id = SelectedTab switch
        {
            TabInstalled => "installed",
            TabGetMods => "getmods",
            TabSaves => "saves",
            TabBepInEx => "bepinex",
            TabSettings => "settings",
            TabAbout => "about",
            _ => "start",
        };
        OpenHelp(id);
    });
    private Command? _helpForTab;

    public void OpenHelp(string id)
    {
        HelpSearch = "";
        SelectedHelp = HelpTopics.FirstOrDefault(t => t.Id == id) ?? HelpTopics.FirstOrDefault();
        SelectedTab = TabHelp;
    }

    private void FilterHelp()
    {
        string search = _helpSearch.Trim();
        HelpTopic? keep = SelectedHelp;
        HelpTopics.Clear();
        foreach (HelpTopic t in AllHelp.Where(t => (DevMode || !t.DeveloperOnly) && t.Matches(search)))
            HelpTopics.Add(t);
        SelectedHelp = keep != null && HelpTopics.Contains(keep) ? keep : HelpTopics.FirstOrDefault();
        Raise(nameof(NoHelpMatches));
    }

    private Command GoTo(int tab) => new(() => SelectedTab = tab);

    private static IReadOnlyList<HelpStep> Steps(params string[] texts) =>
        texts.Select((t, i) => new HelpStep($"{i + 1}", "", t)).ToList();

    /// <summary>Joins numbered step lists under section headings; numbering starts again in each section.</summary>
    private static IReadOnlyList<HelpStep> Sections(params (string Heading, IReadOnlyList<HelpStep> Steps)[] parts) =>
        parts.SelectMany(p => p.Steps.Prepend(HelpStep.Section(p.Heading))).ToList();

    private static IReadOnlyList<HelpStep> Questions(params (string Q, string A)[] items) =>
        items.Select(i => new HelpStep(HelpStep.QuestionMarker, i.Q, i.A)).ToList();

    private IReadOnlyList<HelpTopic> BuildHelp() =>
    [
        new("start", "Getting Started",
            "Four steps take you from an unmodded game to your first mod.",
            Steps(
                "The manager finds Mind Over Magic in Steam by itself. If it can't, click Change folder at the top and pick the game's folder.",
                "Install BepInEx, the mod loader every mod needs. One click on the BepInEx tab does it.",
                "Start the game once and go to the main menu, then close it. BepInEx finishes setting itself up on that first start.",
                "Install mods from the Get Mods tab, then click Launch game at the top. Your mods load automatically."),
            [new("Show the Getting Started guide", ShowGuideAgainCommand), new("Go to BepInEx", GoTo(TabBepInEx)), new("Go to Get Mods", GoTo(TabGetMods))]),

        new("new", "New to Mods?",
            "Answers for people who have never used mods.",
            Questions(
                ("What do I need?", "BepInEx, a free mod loader, plus the mods you want. The Getting Started guide installs BepInEx for you."),
                ("Are mods safe?", "Mods are programs that run inside the game, so only install them from pages you trust, such as Nexus Mods or the author's GitHub page. The one-click list is reviewed before a mod is added."),
                ("Will mods affect my saves?", "Some mods change what is stored in a save. Back up your saves on the Saves tab before trying a new mod, or leave automatic backups on."),
                ("Can I go back to the normal game?", "Yes. Untick Load mods at the top. Nothing is uninstalled, and ticking it again brings your mods back."),
                ("Do mods work with game updates?", "Usually, but an update can break a mod until its author fixes it. Check for updates after the game updates.")),
            [new("Getting Started", new Command(() => OpenHelp("start")))]),

        new("installed", "Installed Tab",
            "Update your mods, switch them on and off, change their settings and save sets of them as profiles.",
            Sections(
                ("Updating mods", Steps(
                    "Click Check for updates on the Installed tab. Mods with a new version show which version is available, and their Update button can be clicked.",
                    "Before you update, the mod's details show what's new in that version. For two weeks after, they still show it, and More > Release notes opens every version's notes.",
                    "Click Update on a mod's row or in its details, or Update all. Close the game first.",
                    "If a new version causes trouble, select the mod and choose More > Roll back to return to the version before. Roll back uses the older version the manager kept when it updated the mod, so it needs Keep older versions of mods turned on in Settings.",
                    "If something breaks after updating several mods, click Roll back updates above the list. It returns every mod updated since you opened the manager to its earlier version, so you can update them again one at a time to find the cause. Mods updated this session show an Updated tag.",
                    "Tick Check for updates when opened, in Settings, to check every time you open the manager.",
                    "More > Reinstall, in a mod's details, downloads the newest version again and replaces its files. It can also reset the mod's settings, which fixes a broken settings file.")),
                ("Profiles", Steps(
                    "On the Installed tab, set up the mods you want, then choose More > Save current mods as... and give the profile a name.",
                    "Pick a profile from the Profile list and click Apply to switch to it. Mods not in the profile are turned off, not deleted.",
                    "More > Export... saves the selected profile as a small file to share. More > Import... adds a profile from a file, and offers any mods you're missing.",
                    "More > Delete removes the selected profile. Your mods aren't touched.")),
                ("Turning mods on and off", Steps(
                    "On the Installed tab, untick a mod to turn it off, and tick it to turn it back on. The change applies the next time you start the game.",
                    "To play without any mods at all, untick Load mods at the top. Tick it again to bring them all back.",
                    "To remove a mod, select it and choose More > Uninstall, then Keep a copy or Delete for good. Delete for good removes it from your computer. If keeping older versions is turned off in Settings, uninstalling always deletes for good.",
                    "Keep a copy removes it from the game but keeps it in your list, tagged Uninstalled. Select it and choose More > Restore to put that copy back, or click Install to get the newest version instead. More > Delete for good removes the copy from your computer and the list.",
                    "Type in the search box above the list to find a mod by name or ID.")),
                ("Changing mod settings", Steps(
                    "On the Installed tab, select a mod and click Settings.",
                    "Change what you like and click Save. Changes apply the next time you start the game.",
                    "Reset all to defaults puts every setting back to the mod's own defaults.",
                    "A mod's settings appear after you've started the game once with that mod.",
                    "To change settings while you play, install Mod Menu from the one-click list."))),
            [new("Check for updates now", CheckUpdatesCommand), new("Go to Installed", GoTo(TabInstalled))]),

        new("getmods", "Get Mods Tab",
            "Install from the one-click list, or from any mod's zip file.",
            Sections(
                ("Installing mods", Steps(
                    "From the one-click list: open Get Mods and click Install next to a mod. The manager downloads and installs it.",
                    "From Nexus Mods or anywhere else: download the mod's zip file (on Nexus, use Manual download). Don't unzip it.",
                    "Drag the zip onto the drop box on the Get Mods tab, or click Choose zip... in the box. The manager puts every file in the right place.",
                    "Installing a newer copy of a mod you already have replaces it, and keeps the old one so you can roll back.",
                    "If a mod needs another mod, it shows a Check tag on the Installed tab saying which one. Install that one too."))),
            [new("Go to Get Mods", GoTo(TabGetMods))]),

        new("saves", "Saves Tab",
            "Back up, restore and delete your schools and saves.",
            Sections(
                ("Saves and save backups", Steps(
                    "Open the Saves tab and click Back up all saves, or select a school and click Back up this school.",
                    "To go back, select a backup and click Restore. Close the game first. Your current saves are backed up first, so a restore can be undone.",
                    "Leave Back up saves before installing or updating mods ticked, and the manager backs up for you when mods change.",
                    "Backups can get large. The Saves tab shows how much space they use. Delete ones you no longer need; deleting a backup can't be undone, but your saves themselves aren't touched.",
                    "To delete a save, select its school, then the save, and click Delete save. To delete a whole school, select it, click Delete school and type its name. Deleted saves go to the Windows Recycle Bin, so you can get them back from there until the bin is emptied. Close the game first."))),
            [new("Back up all saves now", BackUpAllCommand), new("Go to Saves", GoTo(TabSaves))]),

        new("bepinex", "BepInEx Tab",
            "Every Mind Over Magic mod runs on BepInEx 5.",
            Sections(
                ("BepInEx, the mod loader", Steps(
                    "Install or update BepInEx from the BepInEx tab. It comes from BepInEx's official GitHub page, not Nexus Mods.",
                    "After installing it, start the game once so it can finish setting up.",
                    "Updating BepInEx keeps your mods and their settings."))),
            [new("Go to BepInEx", GoTo(TabBepInEx))]),

        new("settings", "Settings Tab",
            "What the manager keeps, how much space it uses, and how to change it.",
            Sections(
                ("Backups and disk space", Steps(
                    "When a mod is updated, replaced or uninstalled, the manager keeps the older version. That's what Roll back and putting an uninstalled mod back use. Mods are small, usually under a few MB each.",
                    "Save backups are much larger: a full backup of every school can be well over 100 MB. The Saves tab shows how much they use, and a notice appears above 2 GB.",
                    "Settings > Mod backups lists every kept version, including copies of uninstalled mods. Restore puts an uninstalled mod back. Delete removes a copy from your computer for good; for a mod that isn't installed, that's the last copy. Delete all removes them all.",
                    "To keep nothing, untick Keep older versions of mods. Roll back then isn't available and uninstalling can't be undone.",
                    "Settings also controls automatic save backups: turn them off, or choose how many to keep. Backups you make yourself are never deleted automatically."))),
            [new("Go to Settings", GoTo(TabSettings)), new("Go to Saves", GoTo(TabSaves))]),

        new("about", "About Tab",
            "Updates for the Mod Manager itself, and where to find it.",
            Sections(
                ("Updating the Mod Manager", Steps(
                    "The manager checks for a new version of itself whenever it checks your mods for updates.",
                    "When one is available, a bar at the top says so. Click What's new to read about it, or Update and restart to install it. Your mods, profiles and settings are kept.",
                    "On the About tab, Check for updates checks right away, and Update installs a new version when there is one.")),
                ("Links", Steps(
                    "GitHub page and Nexus Mods page open the manager's own pages. Alcar's Mods opens every mod by the author.",
                    "The manager collects no analytics and sends nothing about you. It only reads public release pages and the public one-click list."))),
            [new("Go to About", GoTo(TabAbout))]),

        new("trouble", "Something Isn't Working",
            "Common problems and what to do.",
            Questions(
                ("The game updated and something broke.", "Click Check for updates on the Installed tab. If a mod has no fix yet, untick it until its author releases one, and tell the author on the mod's page."),
                ("The manager can't find the game, or found the wrong copy.", "Click Change folder at the top and pick the folder that holds mindovermagic.exe (Steam: right-click the game, Manage, Browse local files)."),
                ("The game won't start, or crashes.", "Untick Load mods and try again. If the game starts, a mod is the cause: turn half your mods off, test, and keep halving until you find it."),
                ("A mod shows a Check tag.", "Select it to see why: usually a missing mod it needs, a duplicate copy, or an error from the last game start. If the mod it needs is on the one-click list, an Install button appears right there. Launch game also warns you about these before the game starts."),
                ("A mod's settings look wrong.", "Open Settings for that mod and click Reset all to defaults. If that doesn't help, choose More > Reinstall and choose to reset its settings."),
                ("A save won't load after trying a mod.", "Turn the mod off, then restore a backup from before you installed it on the Saves tab."),
                ("Reporting a bug to a mod's author.", "Click Copy bug report below and paste it into your report: it lists your game, BepInEx and mod versions and the errors from the last game start, with your folder names removed. Then say what you did and what happened. The mod's page says where to report."),
                ("Something went wrong in the Mod Manager itself.", "Copy bug report includes the manager's own warnings and errors too. The full record is in its log: Open manager log.")),
            [new("Copy bug report", CopyBugReportCommand), new("Open manager log", OpenManagerLogCommand),
             new("Check for updates", CheckUpdatesCommand), new("Go to Saves", GoTo(TabSaves))]),

        new("modders", "For Modders",
            "Tools and notes for people making mods. Shown in developer mode only.",
            Questions(
                ("Developer mode", "Ctrl+Shift+D turns it on or off. It shows builds in BepInEx\\scripts loaded by ScriptEngine, ScriptEngine itself, the Log button, settings files' Open file button, settings marked for developers, and this topic."),
                ("Hot reload", "Install ScriptEngine from the BepInEx tab, then put development builds with their .pdb in BepInEx\\scripts. Press F6 in game to reload them."),
                ("Update checks", "Add AssemblyMetadata ModMenu.UpdateUrl (your GitHub page) and ModMenu.NexusUrl to your project. Publish GitHub releases tagged vX.Y.Z with your zip attached."),
                ("Settings display", "Ship modmanager.json in your mod's folder to choose the names, groups, order and descriptions the settings editor shows. Without it the editor uses your .cfg text. The format is linked from the manager's README on GitHub."),
                ("Zip layout", "BepInEx\\plugins\\YourMod\\... is preferred. Thunderstore packages, one folder of DLLs and loose DLLs also install."),
                ("One-click list", "Send your mod in with Add your mod on the About tab. Every mod is reviewed before it is added.")),
            [new("Open log", OpenLogCommand), new("Go to BepInEx", GoTo(TabBepInEx))],
            DeveloperOnly: true)
    ];

    private Command? _copyBugReport, _openManagerLog;

    public Command CopyBugReportCommand => _copyBugReport ??= new Command(() =>
    {
        try
        {
            System.Windows.Clipboard.SetText(BuildBugReport());
            Status = "Bug report copied. Paste it into your report.";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Status = "Couldn't copy the bug report. Try again.";
        }
    });

    public Command OpenManagerLogCommand => _openManagerLog ??= new Command(
        () => Shell.OpenFile(Core.AppLog.File!), () => Core.AppLog.File is { } f && System.IO.File.Exists(f));

    private string BuildBugReport()
    {
        IReadOnlyList<Core.LogLine> log = [];
        if (_game != null)
        {
            try { log = Core.LogScanner.Read(_game.LogFile); }
            catch (System.IO.IOException) { }
        }
        var mods = Mods.Select(m => new Core.ReportMod(m.Name, m.Unit.Version, m.Guid, m.Unit.State.ToString(), m.Problems)).ToList();
        string[] privatePaths = [_game?.Root ?? "", _paths.Root, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)];
        return Core.BugReport.Build(new Core.ReportInput(
            new AppInfo().Version,
            System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            _game == null ? "not found" : BuildText.Length > 0 ? BuildText : "found (build unknown)",
            _game == null ? "unknown" : BepInExText,
            LoaderEnabled,
            mods, log, privatePaths,
            Core.AppLog.RecentProblems(20)));
    }
}
