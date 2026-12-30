using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>
/// Writes one document by key with SQL++ (ADR-MDA-100). The CAS read with the document goes in the <c>WHERE</c> clause, so a
/// document changed by someone else is not touched; a write is sent once.
/// </summary>
internal sealed class CouchbaseDocumentEditor : IDocumentEditProvider
{
    /// <summary>Largest document, as text, that can be edited.</summary>
    internal const int MaxTextBytes = 1024 * 1024;

    private const string Key = "_id";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public async Task<Result<DocumentSnapshot>> ReadAsync(
        IDatabaseSession session, string objectId, string documentId, CancellationToken cancellationToken)
    {
        if (session is not CouchbaseSession couchbase)
        {
            return CouchbaseErrors.SessionMismatch;
        }

        if (!CouchbaseObjectId.TryParseCollection(objectId, out var bucket, out var scope, out var collection) || documentId.Length == 0)
        {
            return CouchbaseErrors.ObjectNotFound;
        }

        var statement = $"SELECT META(d).id AS id, TOSTRING(META(d).cas) AS cas, d AS doc FROM {CouchbaseObjectId.Keyspace(bucket, scope, collection)} AS d USE KEYS $k";
        var response = await CouchbaseHttp.QueryAsync(
            couchbase.Query, statement, new Dictionary<string, object?> { ["k"] = documentId }, 60, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.IsCancelled ? Result<DocumentSnapshot>.Cancelled() : response.Error!;
        }

        using (response.Value)
        {
            var results = response.Value.RootElement.GetProperty("results");
            if (results.GetArrayLength() == 0)
            {
                return ItemEditErrors.Conflict;
            }

            var row = results[0];
            var content = row.TryGetProperty("doc", out var doc) ? doc : default;
            var reason = DocumentReadOnlyReason.None;
            var node = new JsonObject { [Key] = documentId };
            if (content.ValueKind == JsonValueKind.Object && !content.TryGetProperty(Key, out _))
            {
                foreach (var property in content.EnumerateObject())
                {
                    node[property.Name] = JsonNode.Parse(property.Value.GetRawText());
                }
            }
            else
            {
                reason = DocumentReadOnlyReason.NotEditable;
            }

            var text = node.ToJsonString(Indented);
            node.Remove(Key);
            if (reason == DocumentReadOnlyReason.None && Encoding.UTF8.GetByteCount(text) > MaxTextBytes)
            {
                reason = DocumentReadOnlyReason.TooLarge;
            }

            return new DocumentSnapshot(text, node.ToJsonString(Indented), reason) { Version = row.GetProperty("cas").GetString() };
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
        if (session is not CouchbaseSession couchbase)
        {
            return CouchbaseErrors.SessionMismatch;
        }

        if (!couchbase.IsOpen)
        {
            return CouchbaseErrors.SessionClosed;
        }

        if (couchbase.ReadOnly)
        {
            return CouchbaseErrors.ReadOnly;
        }

        if (!CouchbaseObjectId.TryParseCollection(objectId, out var bucket, out var scope, out var collection))
        {
            return CouchbaseErrors.ObjectNotFound;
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

        var (statement, parameters) = Statement(CouchbaseObjectId.Keyspace(bucket, scope, collection), change.Kind, planned.Value);
        var written = await CouchbaseHttp.WriteAsync(couchbase.Query, statement, parameters, cancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
        {
            return written.Error!;
        }

        return written.Value == 0 ? ItemEditErrors.Conflict : Unit.Value;
    }

    /// <summary>The statement of a checked change; every value is a parameter and every name is quoted.</summary>
    internal static (string Statement, Dictionary<string, object?> Parameters) Statement(string keyspace, DocumentChangeKind kind, CouchbaseDocumentPlan plan)
    {
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal) { ["k"] = plan.Id };
        if (kind == DocumentChangeKind.Insert)
        {
            parameters["d"] = plan.Body;
            return ($"INSERT INTO {keyspace} (KEY, VALUE) VALUES ($k, $d) RETURNING META().id", parameters);
        }

        parameters["cas"] = plan.Cas;
        const string where = " WHERE TOSTRING(META(d).cas) = $cas RETURNING META(d).id";
        if (kind == DocumentChangeKind.Delete)
        {
            return ($"DELETE FROM {keyspace} AS d USE KEYS $k" + where, parameters);
        }

        var set = new List<string>();
        var unset = new List<string>();
        foreach (var field in plan.Fields)
        {
            var path = "d." + CouchbaseObjectId.Quote(field.Field);
            if (field.After is null)
            {
                unset.Add(path);
                continue;
            }

            var name = "p" + set.Count.ToString(CultureInfo.InvariantCulture);
            set.Add(path + " = $" + name);
            parameters[name] = plan.Body![field.Field]?.DeepClone();
        }

        var text = new StringBuilder("UPDATE ").Append(keyspace).Append(" AS d USE KEYS $k");
        if (set.Count > 0)
        {
            text.Append(" SET ").AppendJoin(", ", set);
        }

        if (unset.Count > 0)
        {
            text.Append(" UNSET ").AppendJoin(", ", unset);
        }

        return (text.Append(where).ToString(), parameters);
    }

    /// <summary>Checks a change: the key, the CAS and the fields it changes; pure.</summary>
    internal static Result<CouchbaseDocumentPlan> Plan(DocumentChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var invalid = Error.Validation("couchbase.document_invalid", "The text is not one valid JSON document of up to 1 MiB.");
        JsonObject? original = null;
        JsonObject? edited = null;
        if (change.Kind != DocumentChangeKind.Insert)
        {
            original = Parse(change.Original);
            if (original is null || string.IsNullOrEmpty(change.Version))
            {
                return Error.Validation("couchbase.document_id_invalid", "The document has no key and CAS to identify it.");
            }
        }

        if (change.Kind != DocumentChangeKind.Delete)
        {
            edited = Parse(change.Edited);
            if (edited is null)
            {
                return invalid;
            }
        }

        if (Id(original ?? edited!) is not { } id)
        {
            return Error.Validation("couchbase.document_id_invalid", "The field _id is the document key: a text of up to 250 bytes.");
        }

        if (change.Kind == DocumentChangeKind.Update && Id(edited!) != id)
        {
            return Error.Validation("couchbase.id_cannot_change", "The key of a document cannot change.");
        }

        original?.Remove(Key);
        edited?.Remove(Key);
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
            return Error.Validation("couchbase.no_changes", "Nothing changed.");
        }

        return new CouchbaseDocumentPlan(fields, id, change.Version, edited);
    }

    private static string? Id(JsonObject document) =>
        document[Key] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0
        && Encoding.UTF8.GetByteCount(text) <= 250 ? text : null;

    private static JsonObject? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > MaxTextBytes)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>What a change writes; <paramref name="Body"/> has no <c>_id</c>.</summary>
internal sealed record CouchbaseDocumentPlan(IReadOnlyList<DocumentFieldChange> Fields, string Id, string? Cas, JsonObject? Body);
