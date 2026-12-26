using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The generator of fictitious data, step by step.</summary>
public partial class GenerateDataWindow : Window
{
    private GenerateDataViewModel? _model;

    /// <summary>Creates the window.</summary>
    public GenerateDataWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_model is not null)
            {
                _model.PropertyChanged -= OnModelChanged;
            }

            _model = DataContext as GenerateDataViewModel;
            if (_model is not null)
            {
                _model.PropertyChanged += OnModelChanged;
                BuildPreview();
            }
        };
    }

    /// <summary>Shows the window until it is closed; closing stops what is running.</summary>
    public static async Task ShowAsync(Window owner, GenerateDataViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var window = new GenerateDataWindow { DataContext = model };
        window.Closed += (_, _) => model.Stop();
        var loading = model.LoadAsync();
        await window.ShowDialog(owner);
        await loading;
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GenerateDataViewModel.SelectedPreview))
        {
            BuildPreview();
        }
    }

    // A table of texts: the columns change with the table, so it is written here.
    private void BuildPreview()
    {
        var grid = this.FindControl<Grid>("PreviewGrid");
        if (grid is null)
        {
            return;
        }

        grid.Children.Clear();
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();
        if (_model?.SelectedPreview is not { } preview)
        {
            return;
        }

        foreach (var _ in preview.Columns)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        }

        for (var r = 0; r <= preview.Rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var c = 0; c < preview.Columns.Count; c++)
            {
                var text = r == 0 ? preview.Columns[c] : preview.Rows[r - 1][c];
                var cell = new TextBlock
                {
                    Text = text ?? "NULL",
                    Margin = new Thickness(8, 3),
                    MaxWidth = 260,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Opacity = text is null ? 0.6 : 1,
                    FontWeight = r == 0 ? FontWeight.Bold : FontWeight.Normal,
                };
                AutomationProperties.SetName(cell, preview.Columns[c] + ": " + (text ?? "NULL"));
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }
    }
}
