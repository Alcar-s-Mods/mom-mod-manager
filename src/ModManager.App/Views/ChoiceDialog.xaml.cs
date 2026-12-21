using System.Windows;
using System.Windows.Controls;

namespace ModManager.App.Views;

/// <summary>
/// A row in a dialog list. A row stays on one line, and text that doesn't fit ends in "…" and shows whole in a tooltip,
/// unless <paramref name="Wrap"/> is set. <paramref name="Level"/> indents the row.
/// </summary>
public sealed record DialogRow(string Text, bool Wrap = false, int Level = 0);

/// <summary>A titled list in a dialog.</summary>
public sealed record DialogSection(string Title, IReadOnlyList<DialogRow> Rows);

/// <summary>A question with named answers. The last answer is Cancel (also Esc and closing the window).</summary>
public partial class ChoiceDialog : Window
{
    private int _choice = -1;

    private ChoiceDialog(string heading, IReadOnlyList<DialogSection> sections, string body, IReadOnlyList<string> answers, bool destructive)
    {
        InitializeComponent();
        Title = ViewModels.MainViewModel.Title;
        Heading.Text = heading;
        foreach (DialogSection section in sections)
        {
            Sections.Children.Add(new TextBlock { Text = section.Title, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 4) });
            foreach (DialogRow row in section.Rows)
                Sections.Children.Add(new TextBlock
                {
                    Text = row.Text,
                    ToolTip = row.Wrap ? null : row.Text,
                    TextWrapping = row.Wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    TextTrimming = row.Wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
                    ClipToBounds = true,
                    Margin = new Thickness(12 + 16 * row.Level, 0, 0, 2),
                });
        }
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
    public static int Ask(string heading, string body, IReadOnlyList<string> answers, Window? owner = null, bool destructive = true) =>
        Ask(heading, [], body, answers, owner, destructive);

    /// <summary>The index of the answer picked, or -1 when the window was closed. The sections are listed between the heading and the body.</summary>
    public static int Ask(string heading, IReadOnlyList<DialogSection> sections, string body, IReadOnlyList<string> answers,
        Window? owner = null, bool destructive = true)
    {
#if TEST_BUILD
        if (SelfTest.Running)
            return SelfTest.Answer(heading, string.Join("\n", sections.SelectMany(s => s.Rows.Select(r => r.Text).Prepend(s.Title)).Append(body)), answers);
#endif
        var dialog = new ChoiceDialog(heading, sections, body, answers, destructive) { Owner = owner ?? Application.Current.MainWindow };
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
