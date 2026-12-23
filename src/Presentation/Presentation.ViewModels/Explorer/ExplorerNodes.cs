using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>A line of the explorer tree.</summary>
public abstract partial class ExplorerItemViewModel : ViewModelBase
{
    /// <summary>Whether the line is expanded.</summary>
    [ObservableProperty]
    private bool _isExpanded;

    /// <summary>Whether the line passes the filter.</summary>
    [ObservableProperty]
    private bool _isVisible = true;

    partial void OnIsExpandedChanged(bool value) => OnExpandedChanged(value);

    /// <summary>Called when the line expands or collapses.</summary>
    private protected virtual void OnExpandedChanged(bool expanded)
    {
    }
}

/// <summary>A folder of the explorer: objects of one kind.</summary>
public partial class MetadataFolderViewModel : ExplorerItemViewModel
{
    /// <summary>"3 of 5" while a filter hides part of the folder; <c>null</c> when everything shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltered))]
    private string? _filterNote;

    internal MetadataFolderViewModel(string name, IReadOnlyList<ViewModelBase> items)
    {
        Name = name;
        Items = items;
    }

    /// <summary>Folder name.</summary>
    public string Name { get; }

    /// <summary>The schema node, when this is its folder of tables; it has the menu of tables.</summary>
    public MetadataNodeViewModel? TablesOf { get; internal init; }

    /// <summary>What it holds.</summary>
    public IReadOnlyList<ViewModelBase> Items { get; }

    /// <summary>Whether a filter hides part of the folder.</summary>
    public bool IsFiltered => FilterNote is not null;

    internal void ApplyVisibility(bool expandMatches)
    {
        var shown = Items.Count(i => i is not MetadataNodeViewModel node || node.IsVisible);
        FilterNote = shown < Items.Count ? Strings.Format(Strings.FilteredCount, shown, Items.Count) : null;

        // A folder of tables hidden by its own filter stays, so the filter can be seen and undone.
        var keep = TablesOf?.Owner is { } owner && Items.OfType<MetadataNodeViewModel>().Any(n => owner.HiddenTables.Contains(n.Object.Id));
        IsVisible = Items.Count == 0 || shown > 0 || keep;
        if (expandMatches && IsVisible)
        {
            IsExpanded = true;
        }
    }
}

/// <summary>The folder of tables of a schema: the one with a menu.</summary>
public sealed class TablesFolderViewModel : MetadataFolderViewModel
{
    internal TablesFolderViewModel(string name, IReadOnlyList<ViewModelBase> items, MetadataNodeViewModel schema)
        : base(name, items) => TablesOf = schema;
}

/// <summary>A line of the explorer that is not an object of its own.</summary>
/// <param name="name">Text.</param>
/// <param name="icon">Icon name.</param>
public sealed class ExplorerLeafViewModel(string name, string icon) : ExplorerItemViewModel
{
    /// <summary>Text.</summary>
    public string Name { get; } = name;

    /// <summary>Icon name.</summary>
    public string Icon { get; } = icon;
}
