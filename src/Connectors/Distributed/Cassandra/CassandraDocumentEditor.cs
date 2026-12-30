using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>
/// Writes one row, shown as a JSON object, always with a lightweight transaction (ADR-MDA-101): an insert only when the key is
/// free, an update or delete only when the columns still hold what was read.
/// </summary>
internal sealed class CassandraDocumentEditor : IDocumentEditProvider
{
    /// <summary>Largest row, as text, that can be edited.</summary>
    internal const int MaxTextBytes = 1024 * 1024;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public async Task<Result<DocumentSnapshot>> ReadAsync(
        IDatabaseSession session, string objectId, string documentId, CancellationToken cancellationToken)
    {
        var table = Table(session, objectId);
        if (table.IsFailure)
        {
            return table.Error!;
        }

        var (cassandra, keyspace, name, keys) = table.Value;
        if (Parse(documentId) is not { } key || key.Count != keys.Count || keys.Any(k => key[k] is null))
        {
            return CassandraErrors.ObjectNotFound;
        }

        try
        {
            var text = $"SELECT JSON * FROM {Relation(keyspace, name)} WHERE "
                + string.Join(" AND ", keys.Select(k => CassandraWrites.Quote(k) + " = fromJson(?)"));
            var prepared = await cassandra.Driver.PrepareAsync(text).WaitAsync(cancellationToken).ConfigureAwait(false);
            var rows = await cassandra.Driver.ExecuteAsync(prepared.Bind([.. keys.Select(k => (object)key[k]!.ToJsonString())]))
                .WaitAsync(cancellationToken).ConfigureAwait(false);
            if (rows.FirstOrDefault() is not { } row || Parse(row.GetValue<string>("[json]")) is not { } json)
            {
                return ItemEditErrors.Conflict;
            }

            // The server quotes the names that keep their case.
            var node = new JsonObject();
            foreach (var (column, value) in json)
            {
                node[column is ['"', .., '"'] ? column[1..^1] : column] = value?.DeepClone();
            }

            var shown = node.ToJsonString(Indented);
            var reason = Encoding.UTF8.GetByteCount(shown) > MaxTextBytes ? DocumentReadOnlyReason.TooLarge : DocumentReadOnlyReason.None;
            return new DocumentSnapshot(shown, shown, reason);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CassandraErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public Result<IReadOnlyList<DocumentFieldChange>> Compare(DocumentChange change)
    {
        var parsed = Fields(change);
        return parsed.IsFailure
            ? parsed.Error!
            : Result<IReadOnlyList<DocumentFieldChange>>.Success(parsed.Value.Changes);
    }

    public async Task<Result<Unit>> ApplyAsync(
        IDatabaseSession session, string objectId, DocumentChange change, CancellationToken cancellationToken)
    {
        if (session is CassandraSession { ReadOnly: true })
        {
            return CassandraErrors.ReadOnly;
        }

        var table = Table(session, objectId);
        if (table.IsFailure)
        {
            return table.Error!;
        }

        var (cassandra, keyspace, name, keys) = table.Value;
        var columns = cassandra.Cluster.Metadata.GetTable(keyspace, name)!.TableColumns.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var planned = Plan(change, Relation(keyspace, name), keys, columns);
        if (planned.IsFailure)
        {
            return planned.Error!;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var written = await CassandraWrites.WriteAsync(cassandra, planned.Value.Statement, planned.Value.Values, cancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
        {
            return written.Error!;
        }

        if (written.Value)
        {
            return Unit.Value;
        }

        return change.Kind == DocumentChangeKind.Insert
            ? ItemEditErrors.Rejected("a row with this key already exists.")
            : ItemEditErrors.Conflict;
    }

    /// <summary>The statement of a checked change; values go as JSON parameters and names are quoted. Pure.</summary>
    internal static Result<CassandraRowPlan> Plan(
        DocumentChange change, string relation, IReadOnlyList<string> keys, IReadOnlySet<string> columns)
    {
        var parsed = Fields(change);
        if (parsed.IsFailure)
        {
            return parsed.Error!;
        }

        var (original, edited, changes) = parsed.Value;
        var unknown = (edited ?? original!).Select(p => p.Key).FirstOrDefault(n => !columns.Contains(n));
        if (unknown is not null)
        {
            return Error.Validation("cassandra.column_unknown", $"The table has no column {unknown}.");
        }

        var identity = original ?? edited!;
        if (keys.Any(k => identity[k] is null))
        {
            return Error.Validation("cassandra.key_required", "Every column of the primary key needs a value.");
        }

        if (change.Kind == DocumentChangeKind.Update && changes.Any(c => keys.Contains(c.Field)))
        {
            return Error.Validation("cassandra.id_cannot_change", "The primary key of a row cannot change.");
        }

        var values = new List<string>();
        string Term(JsonNode? value)
        {
            if (value is null)
            {
                return "null";
            }

            values.Add(value.ToJsonString());
            return "fromJson(?)";
        }

        var text = new StringBuilder();
        if (change.Kind == DocumentChangeKind.Insert)
        {
            var given = edited!.Where(p => p.Value is not null).ToList();
            var names = string.Join(", ", given.Select(p => CassandraWrites.Quote(p.Key)));
            var terms = string.Join(", ", given.Select(p => Term(p.Value)));
            text.Append(CultureInfo.InvariantCulture, $"INSERT INTO {relation} ({names}) VALUES ({terms}) IF NOT EXISTS");
            return new CassandraRowPlan(text.ToString(), values);
        }

        if (change.Kind == DocumentChangeKind.Update)
        {
            var sets = changes.Select(c => CassandraWrites.Quote(c.Field) + " = " + Term(edited![c.Field])).ToList();
            text.Append(CultureInfo.InvariantCulture, $"UPDATE {relation} SET {string.Join(", ", sets)}");
        }
        else
        {
            text.Append("DELETE FROM ").Append(relation);
        }

        var where = keys.Select(k => CassandraWrites.Quote(k) + " = " + Term(original![k])).ToList();
        text.Append(" WHERE ").AppendJoin(" AND ", where);

        // An update checks the columns it changes; a delete checks every column outside the key.
        var guarded = change.Kind == DocumentChangeKind.Update
            ? changes.Select(c => c.Field).ToList()
            : original!.Select(p => p.Key).Where(n => !keys.Contains(n)).ToList();
        if (guarded.Count == 0)
        {
            text.Append(" IF EXISTS");
        }
        else
        {
            var conditions = guarded.Select(n => CassandraWrites.Quote(n) + " = " + Term(original![n])).ToList();
            text.Append(" IF ").AppendJoin(" AND ", conditions);
        }

        return new CassandraRowPlan(text.ToString(), values);
    }

    private static Result<(JsonObject? Original, JsonObject? Edited, List<DocumentFieldChange> Changes)> Fields(DocumentChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var invalid = Error.Validation("cassandra.row_invalid", "The text is not one valid JSON object of up to 1 MiB.");
        JsonObject? original = null;
        JsonObject? edited = null;
        if (change.Kind != DocumentChangeKind.Insert && (original = Parse(change.Original)) is null)
        {
            return invalid;
        }

        if (change.Kind != DocumentChangeKind.Delete && (edited = Parse(change.Edited)) is null)
        {
            return invalid;
        }

        var names = (original?.Select(p => p.Key) ?? []).Union(edited?.Select(p => p.Key) ?? [], StringComparer.Ordinal);
        var changes = new List<DocumentFieldChange>();
        foreach (var name in names)
        {
            var before = original is not null && original.TryGetPropertyValue(name, out var b) ? b?.ToJsonString() ?? "null" : null;
            var after = edited is not null && edited.TryGetPropertyValue(name, out var a) ? a?.ToJsonString() ?? "null" : null;
            if (before != after)
            {
                changes.Add(new DocumentFieldChange(name, before, after));
            }
        }

        return change.Kind == DocumentChangeKind.Update && changes.Count == 0
            ? Error.Validation("cassandra.no_changes", "Nothing changed.")
            : (original, edited, changes);
    }

    private static Result<(CassandraSession Session, string Keyspace, string Name, List<string> Keys)> Table(IDatabaseSession session, string objectId)
    {
        if (session is not CassandraSession cassandra)
        {
            return CassandraErrors.SessionMismatch;
        }

        if (!cassandra.IsOpen)
        {
            return CassandraErrors.SessionClosed;
        }

        if (!CassandraObjectId.TryParseRelation(objectId, out var kind, out var keyspace, out var name)
            || kind != Domain.Databases.DatabaseObjectKind.Table
            || cassandra.Cluster.Metadata.GetTable(keyspace, name) is not { } table)
        {
            return CassandraErrors.ObjectNotFound;
        }

        var keys = table.PartitionKeys.Select(c => c.Name).Concat(table.ClusteringKeys.Select(c => c.Item1.Name)).ToList();
        return (cassandra, keyspace, name, keys);
    }

    private static string Relation(string keyspace, string name) => CassandraWrites.Quote(keyspace) + "." + CassandraWrites.Quote(name);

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

/// <summary>One conditional statement and its JSON parameters.</summary>
internal sealed record CassandraRowPlan(string Statement, IReadOnlyList<string> Values);
