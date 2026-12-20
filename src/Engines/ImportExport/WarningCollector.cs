using MyDataAdministrator.Application.Contracts.Export;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>Aggregates conversion warnings by column and kind. It keeps counts, never values.</summary>
internal sealed class WarningCollector
{
    private readonly Dictionary<(string Column, string Kind), (long Count, long FirstRow)> _items = [];

    public void Add(string column, string kind, long row)
    {
        var key = (column, kind);
        _items[key] = _items.TryGetValue(key, out var existing) ? (existing.Count + 1, existing.FirstRow) : (1, row);
    }

    public IReadOnlyList<ExportWarningDto> ToList() =>
        [.. _items.OrderBy(i => i.Value.FirstRow).ThenBy(i => i.Key.Column, StringComparer.Ordinal)
            .Select(i => new ExportWarningDto(i.Key.Column, i.Key.Kind, i.Value.Count, i.Value.FirstRow))];
}
