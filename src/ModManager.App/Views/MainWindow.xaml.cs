using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ModManager.App.ViewModels;

namespace ModManager.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        Tabs.SelectionChanged += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, Tabs) && Tabs.SelectedItem is TabItem tab)
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(tab.BringIntoView));
        };
        Activated += (_, _) => _vm.RaiseGuide();
#if TEST_BUILD
        TestLabView.Attach(this, Tabs, _vm);
#endif
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _vm.StartAsync();
#if TEST_BUILD
        if (SelfTest.Requested)
            await SelfTest.RunAsync(this, Tabs, _vm);
#endif
    }

    /// <summary>Opens a link's page in the browser.</summary>
    private void OnLink(object sender, RoutedEventArgs e) => Shell.OpenUrl(((System.Windows.Documents.Hyperlink)sender).NavigateUri?.ToString());

    /// <summary>Opens a button's menu right-aligned to it: below the button, or above it when there is no room below.</summary>
    private void OnRightMenu(object sender, RoutedEventArgs e)
    {
        var button = (System.Windows.Controls.Button)sender;
        var menu = button.ContextMenu;
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
        menu.CustomPopupPlacementCallback = (popup, target, _) =>
        {
            double scale = VisualTreeHelper.GetDpi(button).DpiScaleY;
            double below = ((FrameworkElement)Content).ActualHeight - button.TranslatePoint(new Point(0, button.ActualHeight), (UIElement)Content).Y;
            bool down = (popup.Height + 4) / scale <= below;
            return [new System.Windows.Controls.Primitives.CustomPopupPlacement(
                new Point(target.Width - popup.Width, down ? target.Height + 4 : -popup.Height - 4),
                System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)];
        };
        menu.DataContext = DataContext;
        menu.IsOpen = true;
    }

    // Selects the row that holds a clicked text box.
    private void OnRowMouseDown(object sender, MouseButtonEventArgs e)
    {
        for (var d = e.OriginalSource as DependencyObject; d != null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is CheckBox or System.Windows.Controls.Primitives.ButtonBase) return;
            if (d is ListBoxItem item) { item.IsSelected = true; return; }
        }
    }

    // Accepts dropped files only on the Get Mods drop box.
    private static bool HasFiles(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop);

    private void OnZoneDragEnter(object sender, DragEventArgs e) => DropZone.Tag = HasFiles(e) ? "over" : null;
    private void OnZoneDragLeave(object sender, DragEventArgs e) => DropZone.Tag = null;

    private void OnZoneDragOver(object sender, DragEventArgs e)
    {
        e.Effects = HasFiles(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnZoneDrop(object sender, DragEventArgs e)
    {
        DropZone.Tag = null;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
            await _vm.InstallZipsAsync(files);
    }
}
