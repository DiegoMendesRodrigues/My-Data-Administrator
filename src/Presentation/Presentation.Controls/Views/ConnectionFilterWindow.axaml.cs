using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Chooses which connections the panel shows; closes with <c>true</c> when applied.</summary>
public partial class ConnectionFilterWindow : Window
{
    private readonly IReadOnlyList<ConnectionChoiceViewModel> _choices;

    /// <summary>Creates an empty window, for the designer.</summary>
    public ConnectionFilterWindow()
        : this([])
    {
    }

    /// <summary>Creates the window for <paramref name="choices"/>.</summary>
    public ConnectionFilterWindow(IReadOnlyList<ConnectionChoiceViewModel> choices)
    {
        InitializeComponent();
        _choices = choices;
        this.FindControl<ItemsControl>("ConnectionChoices")!.ItemsSource = choices;
    }

    /// <summary>The same window for another list, with its own title and explanation.</summary>
    public ConnectionFilterWindow(IReadOnlyList<ConnectionChoiceViewModel> choices, string title, string hint)
        : this(choices)
    {
        Title = title;
        this.FindControl<TextBlock>("FilterHint")!.Text = hint;
    }

    private void OnCheckAll(object? sender, RoutedEventArgs e)
    {
        foreach (var choice in _choices)
        {
            choice.IsShown = true;
        }
    }

    private void OnApply(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
