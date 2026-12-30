using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>
/// Writes one document at a time (ADR-MDA-099). The server's <c>_rev</c> refuses a document that changed; a write is sent once.
/// </summary>
internal sealed class CouchDbDocumentEditor : IDocumentEditProvider
{
    /// <summary>Largest document, as text, that can be edited.</summary>
    internal const int MaxTextBytes = 1024 * 1024;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public async Task<Result<DocumentSnapshot>> ReadAsync(
        IDatabaseSession session, string objectId, string documentId, CancellationToken cancellationToken)
    {
        if (session is not CouchDbSession couch)
        {
            return CouchDbErrors.SessionMismatch;
        }

        if (!CouchDbObjectId.TryParseDatabase(objectId, out var database) || CouchDbNames.DocumentPath(database, documentId) is not { } path)
        {
            return CouchDbErrors.ObjectNotFound;
        }

        var response = await CouchDbHttp.GetAsync(couch.Client, path, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.Error!.Code == "couchdb.not_found" ? ItemEditErrors.Conflict : response.Error!;
        }

        using (response.Value)
        {
            var node = JsonObject.Create(response.Value.RootElement.Clone())!;
            var text = node.ToJsonString(Indented);
            var revision = node["_rev"]?.GetValue<string>();
            node.Remove("_id");
            node.Remove("_rev");
            var reason = Encoding.UTF8.GetByteCount(text) > MaxTextBytes ? DocumentReadOnlyReason.TooLarge : DocumentReadOnlyReason.None;
            return new DocumentSnapshot(text, node.ToJsonString(Indented), reason) { Version = revision };
        }
    }

    public Result<IReadOnlyList<DocumentFieldChange>> Compare(DocumentChange change)
    {
        var planned = Plan(change);
        return planned.IsFailure
            ? planned.Error!
            : Result<IReadOnlyList<DocumentFieldChange>>.Success(planned.Value.Fields);
    }

    public async Task<Result<Unit>> ApplyAsync(
        IDatabaseSession session, string objectId, DocumentChange change, CancellationToken cancellationToken)
    {
        if (session is not CouchDbSession couch)
        {
            return CouchDbErrors.SessionMismatch;
        }

        if (!couch.IsOpen)
        {
            return CouchDbErrors.SessionClosed;
        }

        if (couch.ReadOnly)
        {
            return CouchDbErrors.ReadOnly;
        }

        if (!CouchDbObjectId.TryParseDatabase(objectId, out var database) || !CouchDbNames.IsDatabase(database))
        {
            return CouchDbErrors.ObjectNotFound;
        }

        var planned = Plan(change);
        if (planned.IsFailure)
        {
            return planned.Error!;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var plan = planned.Value;
        var databasePath = Uri.EscapeDataString(database);
        var written = change.Kind switch
        {
            DocumentChangeKind.Insert when plan.Id is null =>
                await CouchDbHttp.WriteAsync(couch.Client, HttpMethod.Post, databasePath, plan.Body, cancellationToken).ConfigureAwait(false),
            DocumentChangeKind.Delete => await CouchDbHttp.WriteAsync(
                couch.Client, HttpMethod.Delete, CouchDbNames.DocumentPath(database, plan.Id!) + "?rev=" + Uri.EscapeDataString(plan.Revision!),
                null, cancellationToken).ConfigureAwait(false),
            _ => await CouchDbHttp.WriteAsync(
                couch.Client, HttpMethod.Put, CouchDbNames.DocumentPath(database, plan.Id!)!, plan.Body, cancellationToken).ConfigureAwait(false),
        };

        // A repeated id on an insert is a refusal, not a change by someone else.
        return written.IsFailure && written.Error!.Code == ItemEditErrors.ConflictCode && change.Kind == DocumentChangeKind.Insert
            ? ItemEditErrors.Rejected("a document with this _id already exists.")
            : written;
    }

    /// <summary>Checks a change: what is sent and the fields it changes; pure.</summary>
    internal static Result<CouchDocumentPlan> Plan(DocumentChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        JsonObject? original = null;
        JsonObject? edited = null;
        if (change.Kind != DocumentChangeKind.Insert)
        {
            original = Parse(change.Original);
            if (original is null || Text(original, "_id") is null || Text(original, "_rev") is null)
            {
                return Error.Validation("couchdb.document_id_invalid", "The document has no _id and _rev to identify it.");
            }
        }

        if (change.Kind != DocumentChangeKind.Delete)
        {
            edited = Parse(change.Edited);
            if (edited is null)
            {
                return Error.Validation("couchdb.document_invalid", "The text is not one valid JSON document of up to 1 MiB.");
            }
        }

        var id = Text(original ?? edited!, "_id");
        if (id is not null && CouchDbNames.DocumentPath("db", id) is null)
        {
            return Error.Validation("couchdb.document_id_invalid", "This _id is reserved by the server or not valid.");
        }

        if (change.Kind == DocumentChangeKind.Insert && edited!.ContainsKey("_rev"))
        {
            return Error.Validation("couchdb.revision_not_allowed", "A new document has no _rev.");
        }

        if (change.Kind == DocumentChangeKind.Update && (Text(edited!, "_id") != id || Text(edited!, "_rev") != Text(original!, "_rev")))
        {
            return Error.Validation("couchdb.id_cannot_change", "The _id and _rev of a document cannot change.");
        }

        var names = (original?.Select(p => p.Key) ?? []).Union(edited?.Select(p => p.Key) ?? [], StringComparer.Ordinal);
        var fields = new List<DocumentFieldChange>();
        foreach (var name in names)
        {
            var before = original is not null && original.TryGetPropertyValue(name, out var b) ? b?.ToJsonString() ?? "null" : null;
            var after = edited is not null && edited.TryGetPropertyValue(name, out var a) ? a?.ToJsonString() ?? "null" : null;
            if (before != after)
            {
                fields.Add(new DocumentFieldChange(name, before, after));
            }
        }

        if (change.Kind == DocumentChangeKind.Update && fields.Count == 0)
        {
            return Error.Validation("couchdb.no_changes", "Nothing changed.");
        }

        return new CouchDocumentPlan(fields, id, original is null ? null : Text(original, "_rev"), edited?.ToJsonString());
    }

    private static string? Text(JsonObject document, string name) =>
        document[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static JsonObject? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > MaxTextBytes)
        {
            return null;
        }

        try
        {
            var node = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false });
            return node as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>What a change writes.</summary>
internal sealed record CouchDocumentPlan(IReadOnlyList<DocumentFieldChange> Fields, string? Id, string? Revision, string? Body);
