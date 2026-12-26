using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>
/// The frame of a confirmation inside a page: warning icon, what the action will do, one line each, and the two buttons
/// (component C2 of the Phase 11 plan).
/// </summary>
public sealed class ConfirmationBox : Border
{
    /// <summary>What the action will do, one line each.</summary>
    public static readonly StyledProperty<IReadOnlyList<string>?> LinesProperty = AvaloniaProperty.Register<ConfirmationBox, IReadOnlyList<string>?>(nameof(Lines));

    /// <summary>Label of the button that goes on.</summary>
    public static readonly StyledProperty<string?> ConfirmTextProperty = AvaloniaProperty.Register<ConfirmationBox, string?>(nameof(ConfirmText));

    /// <summary>Label of the button that gives up.</summary>
    public static readonly StyledProperty<string?> DismissTextProperty = AvaloniaProperty.Register<ConfirmationBox, string?>(nameof(DismissText));

    /// <summary>Runs the action.</summary>
    public static readonly StyledProperty<ICommand?> ConfirmCommandProperty = AvaloniaProperty.Register<ConfirmationBox, ICommand?>(nameof(ConfirmCommand));

    /// <summary>Gives the action up.</summary>
    public static readonly StyledProperty<ICommand?> DismissCommandProperty = AvaloniaProperty.Register<ConfirmationBox, ICommand?>(nameof(DismissCommand));

    private readonly StackPanel _lines = new() { Spacing = 4 };
    private readonly Button _confirm = new() { Name = "ConfirmationYesButton", Classes = { "accent" } };
    private readonly Button _dismiss = new() { Name = "ConfirmationNoButton" };
    private PathIcon? _icon;

    /// <summary>Creates the frame.</summary>
    public ConfirmationBox()
    {
        Padding = new Thickness(12);
        CornerRadius = new CornerRadius(4);
        BorderThickness = new Thickness(1);
        ButtonIcon.SetName(_confirm, "Play");
        ButtonIcon.SetName(_dismiss, "Close");
    }

    /// <summary>What the action will do.</summary>
    public IReadOnlyList<string>? Lines
    {
        get => GetValue(LinesProperty);
        set => SetValue(LinesProperty, value);
    }

    /// <summary>Label of the button that goes on.</summary>
    public string? ConfirmText
    {
        get => GetValue(ConfirmTextProperty);
        set => SetValue(ConfirmTextProperty, value);
    }

    /// <summary>Label of the button that gives up.</summary>
    public string? DismissText
    {
        get => GetValue(DismissTextProperty);
        set => SetValue(DismissTextProperty, value);
    }

    /// <summary>Runs the action.</summary>
    public ICommand? ConfirmCommand
    {
        get => GetValue(ConfirmCommandProperty);
        set => SetValue(ConfirmCommandProperty, value);
    }

    /// <summary>Gives the action up.</summary>
    public ICommand? DismissCommand
    {
        get => GetValue(DismissCommandProperty);
        set => SetValue(DismissCommandProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property == LinesProperty)
        {
            _lines.Children.Clear();
            foreach (var line in Lines ?? [])
            {
                _lines.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
            }
        }
        else if (change.Property == ConfirmTextProperty)
        {
            _confirm.Content = ConfirmText;
        }
        else if (change.Property == DismissTextProperty)
        {
            _dismiss.Content = DismissText;
        }
        else if (change.Property == ConfirmCommandProperty)
        {
            _confirm.Command = ConfirmCommand;
        }
        else if (change.Property == DismissCommandProperty)
        {
            _dismiss.Command = DismissCommand;
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (this.TryFindResource("SystemFillColorCautionBrush", ActualThemeVariant, out var caution) && caution is IBrush brush)
        {
            BorderBrush = brush;
        }

        if (_icon is not null)
        {
            return;
        }

        _icon = DialogIcon.Create(DialogIcon.Warning);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_confirm);
        buttons.Children.Add(_dismiss);
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(_lines);
        body.Children.Add(buttons);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 14 };
        Grid.SetColumn(body, 1);
        grid.Children.Add(_icon);
        grid.Children.Add(body);
        Child = grid;
    }
}
