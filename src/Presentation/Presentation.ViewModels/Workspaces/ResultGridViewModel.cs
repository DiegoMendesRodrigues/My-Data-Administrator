using System.Globalization;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>First page of one result set, formatted for display.</summary>
public sealed class ResultGridViewModel
{
    private const int MaxCellLength = 500;
    private const int MaxBinaryBytes = 32;

    /// <summary>Formats a result page.</summary>
    public ResultGridViewModel(int index, QueryResultPageDto page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Title = Strings.Format(Strings.WorkspaceResultSet, index);
        Columns = [.. page.Columns.Select(c => c.Name)];
        Rows = [.. page.Rows.Select(r => new ResultRowViewModel([.. r.Select(Format)]))];
        HasMoreRows = page.HasMoreRows;
        MoreRowsText = Strings.Format(Strings.WorkspaceMoreRows, Rows.Count);
    }

    /// <summary>Tab header.</summary>
    public string Title { get; }

    /// <summary>Column names.</summary>
    public IReadOnlyList<string> Columns { get; }

    /// <summary>Rows with formatted cells.</summary>
    public IReadOnlyList<ResultRowViewModel> Rows { get; }

    /// <summary>Whether the result set has more rows than shown.</summary>
    public bool HasMoreRows { get; }

    /// <summary>Notice shown when rows were cut.</summary>
    public string MoreRowsText { get; }

    /// <summary>Formats a provider value for a grid cell.</summary>
    public static string Format(object? value)
    {
        var text = value switch
        {
            null => Strings.WorkspaceNull,
            byte[] bytes => "0x" + Convert.ToHexString(bytes.AsSpan(0, Math.Min(bytes.Length, MaxBinaryBytes)))
                + (bytes.Length > MaxBinaryBytes ? "…" : string.Empty),
            IFormattable formattable => formattable.ToString(null, CultureInfo.CurrentCulture),
            _ => value.ToString() ?? string.Empty,
        };

        text = text.ReplaceLineEndings(" ");
        return text.Length > MaxCellLength ? text[..MaxCellLength] + "…" : text;
    }
}

/// <summary>One row of formatted cells.</summary>
/// <param name="Cells">Cell texts, in column order.</param>
public sealed record ResultRowViewModel(IReadOnlyList<string> Cells);
