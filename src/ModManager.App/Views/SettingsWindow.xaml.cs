using System.Windows;
using ModManager.App.ViewModels;
using ModManager.Core.Game;
using ModManager.Core.ModConfig;

namespace ModManager.App.Views;

/// <summary>Edits one mod's BepInEx settings file.</summary>
public partial class SettingsWindow : Window
{
    private readonly ConfigFile _file;
    private readonly List<SettingItem> _items;

    private readonly bool _hasModMenu;

    public SettingsWindow(string modName, ConfigFile file, IReadOnlyDictionary<(string Section, string Key), SettingDisplay> display, bool hasModMenu, bool devMode)
    {
        InitializeComponent();
        _file = file;
        _hasModMenu = hasModMenu;
        OpenFileButton.Visibility = devMode ? Visibility.Visible : Visibility.Collapsed;
        Note.Text = "Changes apply the next time you start the game. " + (hasModMenu
            ? "While the game runs, change settings in game with Mod Menu."
            : "To change settings while you play, install Mod Menu from the one-click list on the Get Mods tab.");
        Title = $"Settings: {modName}";
        Heading.Text = $"{modName} settings";
        _items = file.Entries.Select(e => new SettingItem(e, display.GetValueOrDefault((e.Section, e.Key)))).ToList();
        IEnumerable<SettingItem> shown = _items.Where(i => !i.IsHidden && (devMode || !i.IsDeveloperOnly)).OrderByDescending(i => i.Order);
        var groups = shown.Where(i => !i.IsAdvanced).GroupBy(i => i.Group)
            .Select(g => new SettingSection(g.Key.ToUpperInvariant(), g.ToList())).ToList();
        List<SettingItem> advanced = shown.Where(i => i.IsAdvanced).ToList();
        if (advanced.Count > 0)
            groups.Add(new SettingSection("ADVANCED", advanced));
        Sections.ItemsSource = groups;
    }

    private void OnOpenFile(object sender, RoutedEventArgs e) => Shell.OpenFile(_file.Path);

    private void OnResetAll(object sender, RoutedEventArgs e)
    {
        foreach (SettingItem item in _items)
            item.ResetToDefault();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (_items.Any(i => i.HasError))
        {
            ChoiceDialog.Tell("Some values aren't valid. Fix the ones marked in red, then save.", this);
            return;
        }
        if (GameProcess.IsRunning())
        {
            ChoiceDialog.Tell("Mind Over Magic is running. Close the game first" +
                (_hasModMenu ? ", or change settings in game with Mod Menu." : ", then save again."), this);
            return;
        }
        foreach (SettingItem item in _items)
            item.Apply();
        try
        {
            _file.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ChoiceDialog.Tell(ex.Message, this);
            return;
        }
        DialogResult = true;
    }
}
