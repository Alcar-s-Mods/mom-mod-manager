using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ModManager.Core;

namespace ModManager.App.Views;

public partial class LogWindow : Window
{
    private sealed record Row(string Text, Brush Brush, bool IsProblem);

    private readonly string _file;
    private List<Row> _rows = [];

    public LogWindow(string file)
    {
        InitializeComponent();
        _file = file;
        Load();
    }

    private void Load()
    {
        var error = (Brush)FindResource("Danger");
        var warn = (Brush)FindResource("Warn");
        var normal = (Brush)FindResource("Ink");
        IReadOnlyList<LogLine> lines = LogScanner.Read(_file);
        _rows = lines.Select(l => new Row(l.Text,
            l.Level switch { LogLevel.Error => error, LogLevel.Warning => warn, _ => normal },
            l.Level != LogLevel.Info)).ToList();
        // Count entries, not their continuation lines (stack traces).
        int errors = lines.Count(l => l.Level == LogLevel.Error && l.Text.StartsWith('['));
        int warnings = lines.Count(l => l.Level == LogLevel.Warning && l.Text.StartsWith('['));
        Summary.Text = $"{errors} errors, {warnings} warnings";
        Apply();
    }

    private void Apply() => Lines.ItemsSource = OnlyProblems.IsChecked == true ? _rows.Where(r => r.IsProblem).ToList() : _rows;

    private void OnFilterChanged(object sender, RoutedEventArgs e) => Apply();
    private void OnReload(object sender, RoutedEventArgs e) => Load();
    // Copies the selected lines in log order, not click order.
    private void OnCopy(object sender, ExecutedRoutedEventArgs e)
    {
        var picked = new HashSet<Row>(Lines.SelectedItems.Cast<Row>(), ReferenceEqualityComparer.Instance);
        var text = string.Join(Environment.NewLine, ((IEnumerable<Row>)Lines.ItemsSource).Where(picked.Contains).Select(r => r.Text));
        Clipboard.SetText(text);
    }

    private void OnCanCopy(object sender, CanExecuteRoutedEventArgs e) => e.CanExecute = Lines.SelectedItems.Count > 0;

    private void OnOpen(object sender, RoutedEventArgs e) => Shell.OpenFile(_file);
}
