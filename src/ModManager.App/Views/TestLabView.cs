#if TEST_BUILD
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using ModManager.App.ViewModels;

namespace ModManager.App.Views;

/// <summary>The TEST BUILD stripe and the Test lab tab. Test builds only.</summary>
internal static class TestLabView
{
    public static void Attach(Window window, TabControl tabs, MainViewModel vm)
    {
        string profile = App.Profile switch { "test" => "test data", "fresh" => "first-time user", _ => "real data" };
        window.Title += $"  ·  TEST BUILD ({profile})";

        var content = (UIElement)window.Content;
        window.Content = null;
        var dock = new DockPanel();
        var stripe = new Border
        {
            Background = (Brush)window.FindResource("Danger"),
            Padding = new Thickness(16, 4, 16, 4),
            Child = new TextBlock
            {
                Text = $"TEST BUILD  ·  {profile}  ·  not for players",
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
            },
        };
        DockPanel.SetDock(stripe, Dock.Top);
        dock.Children.Add(stripe);
        dock.Children.Add(content);
        window.Content = dock;

        vm.EnsureTestSnapshot();
        tabs.Items.Add(new TabItem { Header = "Test lab", Content = Build(window) });
    }

    private static UIElement Build(Window w)
    {
        var panel = new StackPanel { MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };

        panel.Children.Add(Section(w, "DATA PROFILE"));
        panel.Children.Add(Text(w, nameof(MainViewModel.TestProfileText)));
        panel.Children.Add(Text(w, nameof(MainViewModel.TestDataFolderText)));
        panel.Children.Add(Buttons(w,
            ("Restart with real data", nameof(MainViewModel.RestartRealCommand)),
            ("Restart with test data", nameof(MainViewModel.RestartTestCommand)),
            ("Restart as a first-time user", nameof(MainViewModel.RestartFreshCommand))));

        panel.Children.Add(Section(w, "TEST GAME"));
        panel.Children.Add(Note(w, "A fake game folder with BepInEx and old mod versions. Install, update and roll back freely, then reset it."));
        var folder = new TextBox { Margin = new Thickness(0, 0, 0, 8) };
        folder.SetBinding(TextBox.TextProperty, new Binding(nameof(MainViewModel.TestGameFolder)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus });
        panel.Children.Add(folder);
        panel.Children.Add(Text(w, nameof(MainViewModel.TestSnapshotText)));
        panel.Children.Add(Buttons(w,
            ("Use test game", nameof(MainViewModel.UseTestGameCommand)),
            ("Use real game", nameof(MainViewModel.UseRealGameCommand)),
            ("Open folder", nameof(MainViewModel.OpenTestGameCommand))));
        panel.Children.Add(Buttons(w,
            ("Reset test game", nameof(MainViewModel.ResetTestGameCommand)),
            ("Save snapshot", nameof(MainViewModel.SaveSnapshotCommand)),
            ("Remove BepInEx (first-time setup)", nameof(MainViewModel.RemoveTestBepInExCommand))));

        panel.Children.Add(Section(w, "DEVELOPER MODE"));
        panel.Children.Add(Note(w, "The test game has ScriptEngine in plugins and a hot-reload build in BepInEx\\scripts, which only show in developer mode."));
        panel.Children.Add(Buttons(w, ("Turn developer mode on or off", nameof(MainViewModel.ToggleDevModeCommand))));

        panel.Children.Add(Section(w, "PRETEND"));
        panel.Children.Add(Check("The game is running", nameof(MainViewModel.PretendGameRunning)));
        panel.Children.Add(Check("GitHub's hourly limit is reached (update checks fail)", nameof(MainViewModel.PretendRateLimited)));
        panel.Children.Add(Check("No mod has a public release yet (404)", nameof(MainViewModel.PretendNoReleases)));
        panel.Children.Add(Buttons(w,
            ("Game was updated", nameof(MainViewModel.PretendGameUpdatedCommand)),
            ("New Mod Manager version", nameof(MainViewModel.PretendSelfUpdateCommand)),
            ("Clear all", nameof(MainViewModel.ClearPretendCommand))));

        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel };
    }

    private static TextBlock Section(Window w, string title) =>
        new() { Text = title, Style = (Style)w.FindResource("SectionTitle"), Margin = new Thickness(0, 16, 0, 8) };

    private static TextBox Note(Window w, string text) =>
        new() { Text = text, Style = (Style)w.FindResource("SelectableMuted"), Margin = new Thickness(0, 0, 0, 8) };

    private static TextBox Text(Window w, string path)
    {
        var box = new TextBox { Style = (Style)w.FindResource("SelectableMuted"), Margin = new Thickness(0, 0, 0, 8) };
        box.SetBinding(TextBox.TextProperty, new Binding(path) { Mode = BindingMode.OneWay });
        return box;
    }

    private static CheckBox Check(string text, string path)
    {
        var box = new CheckBox { Content = text, Margin = new Thickness(0, 0, 0, 8) };
        box.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(path) { Mode = BindingMode.TwoWay });
        return box;
    }

    private static WrapPanel Buttons(Window w, params (string Text, string Command)[] buttons)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach ((string text, string command) in buttons)
        {
            var b = new Button { Content = text, Style = (Style)w.FindResource("QuietButton"), Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(12, 0, 12, 0) };
            b.SetBinding(Button.CommandProperty, new Binding(command));
            row.Children.Add(b);
        }
        return row;
    }
}
#endif
