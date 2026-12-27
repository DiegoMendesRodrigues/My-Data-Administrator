using System.Globalization;
using MyDataAdministrator.Presentation.ViewModels.Items;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

// Editing of documents and keys (ADR-MDA-080, ADR-MDA-081). Only the connectors that were tested for writes offer it; the use
// cases check the capability and the read-only profile again.
public sealed partial class SessionWorkspaceViewModel
{
    /// <summary>Whether documents of this connection can be edited.</summary>
    public bool CanEditDocuments => Profile.ConnectorId == "mongodb" && !Profile.ReadOnly;

    /// <summary>Whether keys of this connection can be edited.</summary>
    public bool CanEditKeys => Profile.ConnectorId == "redis" && !Profile.ReadOnly;

    /// <summary>
    /// The window that edits the document <paramref name="documentId"/> of a collection, or a new one; <paramref name="saved"/>
    /// reads the grid again.
    /// </summary>
    internal DocumentEditViewModel? CreateDocumentEdit(
        string objectId, string name, string? documentId, DocumentEditMode mode, Func<Task> saved) =>
        CanEditDocuments && (mode == DocumentEditMode.New || documentId is not null)
            ? new DocumentEditViewModel(this, objectId, name, documentId, mode, saved)
            : null;

    /// <summary>The window that creates a document in the collection of <paramref name="node"/>.</summary>
    public DocumentEditViewModel? CreateDocumentIn(MetadataNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return CreateDocumentEdit(node.Object.Id, node.Object.Name, null, DocumentEditMode.New, () => Task.CompletedTask);
    }

    /// <summary>The window that creates a collection in a database, or drops the collection of <paramref name="node"/> (ADR-MDA-084).</summary>
    public DocumentEditViewModel? ChangeCollection(MetadataNodeViewModel node, bool drop)
    {
        ArgumentNullException.ThrowIfNull(node);
        var wanted = drop ? "table/" : "catalog/";
        return CanEditDocuments && node.Object.Id.StartsWith(wanted, StringComparison.Ordinal)
            ? new DocumentEditViewModel(
                this, node.Object.Id, node.Object.Name, null,
                drop ? DocumentEditMode.DropCollection : DocumentEditMode.NewCollection, RefreshObjectsAsync)
            : null;
    }

    /// <summary>The window that creates a key in the logical database of <paramref name="node"/>.</summary>
    public KeyEditViewModel? CreateKeyIn(MetadataNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var parts = node.Object.Id.Split('/');
        return CanEditKeys && parts is ["catalog" or "table", var number]
            && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var database)
                ? new KeyEditViewModel(this, database, [], string.Empty, KeyEditMode.New, () => Task.CompletedTask)
                : null;
    }
}
