using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>Asks for one line of text; closes with it, trimmed, or with <c>null</c> when cancelled.</summary>
public sealed class TextPromptWindow : Window
{
    /// <summary>Creates the window.</summary>
    /// <param name="title">Title.</param>
    /// <param name="label">What is asked.</param>
    /// <param name="initial">Text to start from, selected.</param>
    /// <param name="problem">Why a text is not accepted, or <c>null</c>.</param>
    public TextPromptWindow(string title, string label, string initial, Func<string, string?> problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        Title = title;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;

        var box = new TextBox { Name = "PromptText", Text = initial };
        AutomationProperties.SetName(box, label);
        var why = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75 };
        var ok = new Button { Name = "PromptOk", Content = Strings.PromptOk, Classes = { "accent" }, IsDefault = true, MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancel = new Button { Content = Strings.ConnectionFilterCancel, IsCancel = true, MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) => Close(box.Text?.Trim());
        cancel.Click += (_, _) => Close(null);

        void Check()
        {
            var text = box.Text ?? string.Empty;
            var refused = problem(text);
            ok.IsEnabled = refused is null;

            // An empty box needs no explanation.
            why.Text = text.Trim().Length == 0 ? null : refused;
        }

        box.TextChanged += (_, _) => Check();
        Check();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = label });
        panel.Children.Add(box);
        panel.Children.Add(why);
        panel.Children.Add(buttons);
        Content = panel;
        Opened += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
    }
}
