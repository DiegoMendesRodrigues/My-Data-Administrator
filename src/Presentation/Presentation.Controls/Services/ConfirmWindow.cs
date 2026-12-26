using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>A yes or no question before something that cannot be undone; closes with <c>true</c> only on the action button.</summary>
public sealed class ConfirmWindow : Window
{
    /// <summary>Creates the window.</summary>
    /// <param name="title">Title.</param>
    /// <param name="question">What is asked.</param>
    /// <param name="action">Label of the button that goes on.</param>
    public ConfirmWindow(string title, string question, string action)
    {
        Title = title;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var yes = new Button { Name = "ConfirmYesButton", Content = action, Classes = { "accent" }, MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
        var no = new Button { Name = "ConfirmNoButton", Content = Strings.EditCancel, IsCancel = true, IsDefault = true, MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
        yes.Click += (_, _) => Close(true);
        no.Click += (_, _) => Close(false);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(yes);
        buttons.Children.Add(no);
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 16 };
        var message = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 14 };
        var text = new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(text, 1);
        message.Children.Add(DialogIcon.Create(DialogIcon.Warning));
        message.Children.Add(text);
        panel.Children.Add(message);
        panel.Children.Add(buttons);
        Content = panel;
        Opened += (_, _) => no.Focus();
    }
}
