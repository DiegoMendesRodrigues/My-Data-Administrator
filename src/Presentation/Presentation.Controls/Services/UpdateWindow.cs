using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>The answer of "Ajuda, Verificar atualizações": this is the current version, or there is a new one (ADR-MDA-007).</summary>
public sealed class UpdateWindow : Window
{
    /// <summary>Creates the window.</summary>
    /// <param name="hasNewVersion">Whether the published version is not the one running.</param>
    public UpdateWindow(bool hasNewVersion)
    {
        Title = hasNewVersion ? Strings.UpdateNewTitle : Strings.UpdateCurrentTitle;
        SizeToContent = SizeToContent.WidthAndHeight;
        MinWidth = 420;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var icon = DialogIcon.Create(hasNewVersion ? DialogIcon.Warning : DialogIcon.Success);
        icon.VerticalAlignment = VerticalAlignment.Center;
        if (hasNewVersion && Avalonia.Application.Current is { } app
            && app.TryGetResource("IconRedBrush", app.ActualThemeVariant, out var red) && red is IBrush paint)
        {
            icon.Foreground = paint;
        }

        var text = new TextBlock
        {
            Name = "UpdateText",
            Text = hasNewVersion ? Strings.UpdateNewText : Strings.UpdateCurrentText,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var message = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        message.Children.Add(icon);
        message.Children.Add(text);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var close = new Button { Name = "UpdateClose", Content = Strings.CloseButton, IsCancel = true, IsDefault = !hasNewVersion, MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
        ButtonIcon.SetName(close, "Close");
        close.Click += (_, _) => Close();
        if (hasNewVersion)
        {
            var download = Green(new Button { Name = "UpdateDownload", Content = Strings.UpdateDownload, IsDefault = true });
            download.Click += async (_, _) =>
            {
                // A constant of the application, never an address read from the answer.
                await Launcher.LaunchUriAsync(UpdatesViewModel.DownloadPage);
                Close();
            };
            buttons.Children.Add(download);
        }

        buttons.Children.Add(close);

        var content = new StackPanel { Spacing = 20, Margin = new Thickness(20) };
        content.Children.Add(message);
        content.Children.Add(buttons);
        Content = content;
        Opened += (_, _) => ((Button)buttons.Children[0]).Focus();
    }

    // White on this green stays readable in both themes; the theme's hover and pressed colors are replaced too.
    private static Button Green(Button button)
    {
        foreach (var (state, color) in new[] { ("", "#1E7E34"), ("PointerOver", "#19692C"), ("Pressed", "#145523") })
        {
            button.Resources["ButtonBackground" + state] = new SolidColorBrush(Color.Parse(color));
            button.Resources["ButtonForeground" + state] = Brushes.White;
        }

        return button;
    }
}
