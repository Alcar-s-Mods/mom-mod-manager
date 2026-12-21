using System.Windows;

namespace ModManager.App.Views;

/// <summary>Asks for a name, with an optional tick box.</summary>
public partial class NameDialog : Window
{
    public string Value => Input.Text.Trim();
    public bool OptionChecked => Option.IsChecked == true;

    public NameDialog(string prompt, string initial = "", string? option = null, bool optionDefault = false)
    {
        InitializeComponent();
        Prompt.Text = prompt;
        Input.Text = initial;
        if (option != null)
        {
            Option.Content = option;
            Option.IsChecked = optionDefault;
            Option.Visibility = Visibility.Visible;
        }
        Loaded += (_, _) => { Input.Focus(); Input.SelectAll(); };
    }

#if TEST_BUILD
    /// <summary>Answered by the self-test while it runs.</summary>
    public new bool? ShowDialog()
    {
        if (!SelfTest.Running)
            return base.ShowDialog();
        string? name = SelfTest.Name(Prompt.Text);
        if (name == null)
            return false;
        Input.Text = name;
        return true;
    }

#endif
    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (Value.Length > 0)
            DialogResult = true;
    }
}
