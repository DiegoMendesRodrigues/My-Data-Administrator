using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>The message about the last action, with an icon that tells success, failure or plain information.</summary>
public sealed class StatusLine : Grid
{
    /// <summary>The message; the line is hidden without one.</summary>
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<StatusLine, string?>(nameof(Text));

    /// <summary>Whether the message is a failure, when the page knows it.</summary>
    public static readonly StyledProperty<bool> IsErrorProperty = AvaloniaProperty.Register<StatusLine, bool>(nameof(IsError));

    private readonly PathIcon _icon = new() { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
    private readonly SelectableTextBlock _text = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Creates the line.</summary>
    public StatusLine()
    {
        ColumnDefinitions = new ColumnDefinitions("Auto,*");
        ColumnSpacing = 6;
        SetColumn(_text, 1);
        Children.Add(_icon);
        Children.Add(_text);
        IsVisible = false;
    }

    /// <summary>The message.</summary>
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>Whether the message is a failure.</summary>
    public bool IsError
    {
        get => GetValue(IsErrorProperty);
        set => SetValue(IsErrorProperty, value);
    }

    /// <summary>Name of the icon shown: <c>Success</c>, <c>Failure</c> or <c>Information</c>.</summary>
    public string Kind => UserNotices.ErrorOf(Text) switch
    {
        _ when IsError => "Failure",
        true => "Failure",
        false => "Success",
        null => "Information",
    };

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty || change.Property == IsErrorProperty)
        {
            Refresh();
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UserNotices.Changed += OnResult;
        Refresh();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UserNotices.Changed -= OnResult;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnResult(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Refresh);

    private void Refresh()
    {
        _text.Text = Text;
        IsVisible = !string.IsNullOrEmpty(Text);
        AutomationProperties.SetName(this, Text ?? string.Empty);
        var kind = Kind;
        var brush = kind == "Success" ? "IconGreenBrush" : kind == "Failure" ? "IconRedBrush" : "IconBlueBrush";
        if (this.TryFindResource("Icon" + kind, out var data))
        {
            _icon.Data = (Geometry)data!;
        }

        if (this.TryFindResource(brush, out var color))
        {
            _icon.Foreground = (IBrush)color!;
        }
    }
}
