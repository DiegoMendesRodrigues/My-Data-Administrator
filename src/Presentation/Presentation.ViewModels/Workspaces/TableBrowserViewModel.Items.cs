using System.Globalization;
using MyDataAdministrator.Presentation.ViewModels.Items;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

// The identity of each row of the page, with its own types, to open one document or one key (ADR-MDA-080, ADR-MDA-081).
public sealed partial class TableBrowserViewModel
{
    private readonly Dictionary<IReadOnlyList<object?>, string> _rowIds = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether this grid is a collection whose documents can be edited.</summary>
    public bool CanEditDocuments => !_attached && _owner.CanEditDocuments && _objectId.StartsWith("table/", StringComparison.Ordinal);

    /// <summary>Whether this grid is the keys of a database whose keys can be edited.</summary>
    public bool CanEditKeys => !_attached && _owner.CanEditKeys && _objectId.StartsWith("table/", StringComparison.Ordinal);

    private void RememberRows(IReadOnlyList<IReadOnlyList<object?>> rows, IReadOnlyList<string?>? ids)
    {
        _rowIds.Clear();
        for (var i = 0; ids is not null && i < rows.Count && i < ids.Count; i++)
        {
            if (ids[i] is { } id)
            {
                _rowIds[rows[i]] = id;
            }
        }
    }

    /// <summary>The window of a cell menu action, or <c>null</c> when the row cannot be identified.</summary>
    public ItemEditViewModel? Open(string action, IReadOnlyList<object?>? raw) => action switch
    {
        "CellEditDocument" => DocumentEdit(raw, DocumentEditMode.Edit),
        "CellNewDocument" => DocumentEdit(raw, DocumentEditMode.New),
        "CellDuplicateDocument" => DocumentEdit(raw, DocumentEditMode.Duplicate),
        "CellDeleteDocument" => DocumentEdit(raw, DocumentEditMode.Delete),
        "CellEditKey" => KeyEdit(raw, KeyEditMode.Edit),
        "CellKeyExpiry" => KeyEdit(raw, KeyEditMode.Expiry),
        "CellDeleteKey" => KeyEdit(raw, KeyEditMode.Delete),
        _ => null,
    };

    /// <summary>The window for the document of <paramref name="raw"/>, or a new one.</summary>
    internal DocumentEditViewModel? DocumentEdit(IReadOnlyList<object?>? raw, DocumentEditMode mode)
    {
        if (!CanEditDocuments)
        {
            return null;
        }

        var id = raw is not null && _rowIds.TryGetValue(raw, out var found) ? found : null;
        return _owner.CreateDocumentEdit(_objectId, Name, id, mode, () => LoadAsync());
    }

    /// <summary>The window for the key of <paramref name="raw"/>.</summary>
    internal KeyEditViewModel? KeyEdit(IReadOnlyList<object?>? raw, KeyEditMode mode)
    {
        if (!CanEditKeys || raw is null || !_rowIds.TryGetValue(raw, out var id)
            || !int.TryParse(_objectId.AsSpan("table/".Length), NumberStyles.None, CultureInfo.InvariantCulture, out var database))
        {
            return null;
        }

        var name = raw.Count > 0 ? raw[0]?.ToString() ?? string.Empty : string.Empty;
        return new KeyEditViewModel(_owner, database, Convert.FromBase64String(id), name, mode, () => LoadAsync());
    }
}
