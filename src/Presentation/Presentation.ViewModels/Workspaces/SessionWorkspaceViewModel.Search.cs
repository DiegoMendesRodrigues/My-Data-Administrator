using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>What the search of the whole database opens in the session it came from (ADR-MDA-074).</summary>
public sealed partial class SessionWorkspaceViewModel
{
    /// <summary>Opens a table filtered by a column that contains a text.</summary>
    internal async Task OpenFilteredAsync(string objectId, string name, string column, string term)
    {
        var browser = new TableBrowserViewModel(this, objectId, name, isTable: true);
        EnsureTab();
        var tab = ActiveTab;
        tab.AttachAnalysis(browser.Grid, null);
        tab.Results.Add(browser.Grid);
        tab.SelectedResult = browser.Grid;
        await browser.ApplyCriteriaAsync([new BrowseFilterDto(column, BrowseOperator.Contains, term)], []);

        // The bar of the grid says what filters it.
        browser.SelectedFilterColumn = browser.FilterColumns.FirstOrDefault(c => c.Value == column) ?? browser.SelectedFilterColumn;
        browser.SelectedOperator = browser.Operators.First(o => o.Value == nameof(BrowseOperator.Contains));
        browser.FilterValue = term;
    }

    /// <summary>
    /// The nodes from the root of the explorer to the object found, loading what is needed; <c>null</c> when it is not there.
    /// </summary>
    internal async Task<IReadOnlyList<MetadataNodeViewModel>?> FindNodePathAsync(FoundObject found)
    {
        await OnNavigatedToAsync();
        return await WalkAsync([.. Objects], found, 0);
    }

    /// <summary>The nodes from the root to the object with this id; <c>null</c> when it no longer exists.</summary>
    internal async Task<IReadOnlyList<MetadataNodeViewModel>?> FindNodePathByIdAsync(string objectId)
    {
        await OnNavigatedToAsync();
        return await WalkByIdAsync([.. Objects], objectId, 0);
    }

    private static async Task<IReadOnlyList<MetadataNodeViewModel>?> WalkByIdAsync(
        IReadOnlyList<MetadataNodeViewModel> level, string objectId, int depth)
    {
        foreach (var node in level.Where(n => !n.IsPlaceholder))
        {
            if (node.Object.Id == objectId)
            {
                return [node];
            }

            if (depth < 3 && node.Object.Kind is DatabaseObjectKind.Server or DatabaseObjectKind.Catalog or DatabaseObjectKind.Schema)
            {
                await node.EnsureLoadedAsync();
                if (await WalkByIdAsync([.. node.Children], objectId, depth + 1) is { } below)
                {
                    return [node, .. below];
                }
            }
        }

        return null;
    }

    /// <summary>Opens the data of a table, view or collection in the active tab.</summary>
    internal Task OpenObjectAsync(MetadataNodeViewModel node) => OpenTableAsync(node);

    private static async Task<IReadOnlyList<MetadataNodeViewModel>?> WalkAsync(
        IReadOnlyList<MetadataNodeViewModel> level, FoundObject found, int depth)
    {
        foreach (var node in level.Where(n => !n.IsPlaceholder))
        {
            if (node.Object.Kind is DatabaseObjectKind.Server or DatabaseObjectKind.Catalog or DatabaseObjectKind.Schema)
            {
                // Another schema is not read: what is asked for is not in it.
                if (depth >= 3 || (node.Object.Kind == DatabaseObjectKind.Schema && found.Schema is not null && !Same(node.Object.Name, found.Schema))
                    || (node.Object.Kind == DatabaseObjectKind.Catalog && found.Schema is not null && node.Object.Schema is { } schema && !Same(schema, found.Schema)))
                {
                    continue;
                }

                await node.EnsureLoadedAsync();
                if (await WalkAsync([.. node.Children], found, depth + 1) is { } below)
                {
                    return [node, .. below];
                }

                continue;
            }

            if (await MatchAsync(node, found) is { } path)
            {
                return path;
            }
        }

        return null;
    }

    private static async Task<IReadOnlyList<MetadataNodeViewModel>?> MatchAsync(MetadataNodeViewModel node, FoundObject found)
    {
        var kind = node.Object.Kind;
        var tableLike = kind is DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView or DatabaseObjectKind.Collection;
        if (found.Kind is FoundObjectKind.Table or FoundObjectKind.View)
        {
            return tableLike && Same(node.Object.Name, found.Name) ? [node] : null;
        }

        if (found.Kind == FoundObjectKind.Routine)
        {
            return !tableLike && Same(node.Object.Name, found.Name) ? [node] : null;
        }

        // A column, index or trigger is under its table; without a table name it is a line of the schema.
        if (found.Table is null)
        {
            return !tableLike && Same(node.Object.Name, found.Name) ? [node] : null;
        }

        if (!tableLike || !Same(node.Object.Name, found.Table))
        {
            return null;
        }

        await node.EnsureLoadedAsync();
        var wanted = found.Kind switch
        {
            FoundObjectKind.Column => DatabaseObjectKind.Column,
            FoundObjectKind.Index => DatabaseObjectKind.Index,
            _ => DatabaseObjectKind.Trigger,
        };
        var child = node.Children.FirstOrDefault(c => c.Object.Kind == wanted && Same(c.Object.Name, found.Name));

        // The table is shown even when the child is not listed (a connector that does not read it).
        return child is null ? [node] : [node, child];
    }

    private static bool Same(string first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
}
