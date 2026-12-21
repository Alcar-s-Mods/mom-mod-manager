using System.Windows;
using System.Windows.Controls;

namespace ModManager.App.Views;

/// <summary>A question with named answers. The last answer is Cancel (also Esc and closing the window).</summary>
public partial class ChoiceDialog : Window
{
    private int _choice = -1;

    private ChoiceDialog(string heading, string body, IReadOnlyList<string> answers, bool destructive)
    {
        InitializeComponent();
        Title = ViewModels.MainViewModel.Title;
        Heading.Text = heading;
        Body.Text = body;
        if (body.Length == 0)
            Body.Visibility = Visibility.Collapsed;
        for (int i = 0; i < answers.Count; i++)
        {
            int index = i;
            bool cancel = i == answers.Count - 1;
            var button = new Button
            {
                Content = answers[i],
                MinWidth = 100,
                Margin = new Thickness(8, 0, 0, 0),
                IsCancel = cancel,
                IsDefault = i == 0,
            };
            if (i > 0)
                button.Style = (Style)FindResource(cancel || !destructive ? "QuietButton" : "DangerSolid");
            button.Click += (_, _) => { _choice = index; DialogResult = true; };
            Buttons.Children.Add(button);
        }
    }

    /// <summary>The index of the answer picked, or -1 when the window was closed.</summary>
    public static int Ask(string heading, string body, IReadOnlyList<string> answers, Window? owner = null, bool destructive = true)
    {
#if TEST_BUILD
        if (SelfTest.Running)
            return SelfTest.Answer(heading, body, answers);
#endif
        var dialog = new ChoiceDialog(heading, body, answers, destructive) { Owner = owner ?? Application.Current.MainWindow };
        dialog.ShowDialog();
        return dialog._choice;
    }

    /// <summary>A yes/no question; the first paragraph is the heading.</summary>
    public static bool Confirm(string text, Window? owner = null)
    {
        (string heading, string body) = Split(text);
        return Ask(heading, body, ["Yes", "No"], owner) == 0;
    }

    /// <summary>A message with an OK button; the first paragraph is the heading.</summary>
    public static void Tell(string text, Window? owner = null)
    {
        (string heading, string body) = Split(text);
        Ask(heading, body, ["OK"], owner);
    }

    private static (string Heading, string Body) Split(string text)
    {
        int gap = text.IndexOf("\n\n", StringComparison.Ordinal);
        return gap < 0 ? (text, "") : (text[..gap], text[(gap + 2)..]);
    }
}
