using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>A message of the application: icon, text that can be copied and "OK".</summary>
public sealed class MessageWindow : Window
{
    /// <summary>Creates the window.</summary>
    /// <param name="isError">Whether it reports a failure.</param>
    /// <param name="text">What happened.</param>
    public MessageWindow(bool isError, string text)
    {
        Message = text;
        Title = isError ? Strings.MessageErrorTitle : Strings.MessageTitle;
        Width = 460;
        MaxHeight = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var icon = new PathIcon { Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Top };
        if (Avalonia.Application.Current is { } app)
        {
            if (app.TryGetResource(isError ? "IconClose" : "IconBell", app.ActualThemeVariant, out var data))
            {
                icon.Data = data as Geometry;
            }

            if (app.TryGetResource(isError ? "IconRedBrush" : "IconBlueBrush", app.ActualThemeVariant, out var brush) && brush is IBrush color)
            {
                icon.Foreground = color;
            }
        }

        var body = new ScrollViewer
        {
            MaxHeight = 280,
            Content = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
        };
        var ok = new Button { Content = "OK", IsDefault = true, IsCancel = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += (_, _) => Close();

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnSpacing = 14, RowSpacing = 16, Margin = new Thickness(18) };
        Grid.SetColumn(body, 1);
        Grid.SetRow(ok, 1);
        Grid.SetColumnSpan(ok, 2);
        grid.Children.Add(icon);
        grid.Children.Add(body);
        grid.Children.Add(ok);
        Content = grid;
        Opened += (_, _) => ok.Focus();
    }

    /// <summary>The text shown.</summary>
    public string Message { get; }
}
