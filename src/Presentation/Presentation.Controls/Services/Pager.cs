using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>Page numbers of a list: <c>&lt; 1 2 3 4 … 40 &gt;</c>, centered, with the current page framed.</summary>
public sealed class Pager : StackPanel
{
    /// <summary>Page being shown, from 1.</summary>
    public static readonly StyledProperty<int> PageProperty = AvaloniaProperty.Register<Pager, int>(nameof(Page), 1);

    /// <summary>How many pages there are.</summary>
    public static readonly StyledProperty<int> PageCountProperty = AvaloniaProperty.Register<Pager, int>(nameof(PageCount), 1);

    /// <summary>Command that goes to the page given as parameter.</summary>
    public static readonly StyledProperty<ICommand?> GoCommandProperty = AvaloniaProperty.Register<Pager, ICommand?>(nameof(GoCommand));

    /// <summary>Creates the pager.</summary>
    public Pager()
    {
        Orientation = Orientation.Horizontal;
        HorizontalAlignment = HorizontalAlignment.Center;
        Spacing = 4;
        Build();
    }

    /// <summary>Page being shown.</summary>
    public int Page
    {
        get => GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    /// <summary>How many pages there are.</summary>
    public int PageCount
    {
        get => GetValue(PageCountProperty);
        set => SetValue(PageCountProperty, value);
    }

    /// <summary>Command that goes to a page.</summary>
    public ICommand? GoCommand
    {
        get => GetValue(GoCommandProperty);
        set => SetValue(GoCommandProperty, value);
    }

    /// <summary>The numbers to show; <see langword="null"/> stands for the pages left out.</summary>
    public static IReadOnlyList<int?> Numbers(int page, int count)
    {
        if (count <= 7)
        {
            return [.. Enumerable.Range(1, Math.Max(1, count)).Select(n => (int?)n)];
        }

        if (page <= 3)
        {
            return [1, 2, 3, 4, null, count];
        }

        return page >= count - 2
            ? [1, null, count - 3, count - 2, count - 1, count]
            : [1, null, page - 1, page, page + 1, null, count];
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property == PageProperty || change.Property == PageCountProperty || change.Property == GoCommandProperty)
        {
            Build();
        }
    }

    private void Build()
    {
        Children.Clear();
        Children.Add(Step("<", "PreviousPageButton", Page - 1, Strings.PagerPrevious, Page > 1));
        foreach (var number in Numbers(Page, PageCount))
        {
            if (number is not { } n)
            {
                Children.Add(new TextBlock { Text = "…", Width = 32, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6 });
                continue;
            }

            var button = Step(n.ToString(System.Globalization.CultureInfo.InvariantCulture), "Page" + n, n, Strings.Format(Strings.PagerPage, n), true);
            if (n == Page)
            {
                button.BorderThickness = new Thickness(1);
                button[!Button.BorderBrushProperty] = button.GetResourceObservable("IconBlueBrush").ToBinding();
            }

            Children.Add(button);
        }

        Children.Add(Step(">", "NextPageButton", Page + 1, Strings.PagerNext, Page < PageCount));
    }

    private Button Step(string text, string name, int target, string description, bool enabled)
    {
        var button = new Button
        {
            Name = name,
            Content = text,
            MinWidth = 32,
            Height = 32,
            Padding = new Thickness(6, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(3),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Command = GoCommand,
            CommandParameter = target,
        };
        button[!Button.ForegroundProperty] = button.GetResourceObservable("IconBlueBrush").ToBinding();

        // A disabled arrow stays where it is, faded, instead of becoming a grey block.
        button.IsEnabled = enabled;
        button.Opacity = enabled ? 1 : 0.35;
        button.Resources["ButtonBackgroundDisabled"] = Brushes.Transparent;
        AutomationProperties.SetName(button, description);
        ToolTip.SetTip(button, description);
        return button;
    }
}
