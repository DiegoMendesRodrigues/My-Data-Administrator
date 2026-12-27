using System.Text;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// Writes one document at a time (ADR-MDA-080). Everything goes through canonical Extended JSON, so no BSON type changes; an
/// update sends <c>$set</c> and <c>$unset</c> only for the top-level fields that changed, filtered by <c>_id</c> and by the
/// values and types that were read. A send is never repeated (the client has retryable writes off).
/// </summary>
internal sealed class MongoDbDocumentEditor : IDocumentEditProvider
{
    /// <summary>Largest document, as canonical text, that can be edited.</summary>
    internal const int MaxTextBytes = 1024 * 1024;

    private static readonly JsonWriterSettings Indented = new() { OutputMode = JsonOutputMode.CanonicalExtendedJson, Indent = true };

    private static readonly JsonWriterSettings Compact = new() { OutputMode = JsonOutputMode.CanonicalExtendedJson };

    public async Task<Result<DocumentSnapshot>> ReadAsync(
        IDatabaseSession session, string objectId, string documentId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session is not MongoDbSession mongo)
        {
            return MongoDbErrors.SessionMismatch;
        }

        if (!mongo.IsOpen)
        {
            return MongoDbErrors.SessionClosed;
        }

        if (!MongoDbObjectId.TryParseCollection(objectId, out var databaseName, out var collectionName))
        {
            return MongoDbErrors.ObjectNotFound;
        }

        var id = Parse(documentId);
        if (id.IsFailure || !id.Value.TryGetValue("_id", out var value))
        {
            return Error.Validation("mongodb.document_id_invalid", "The document has no _id to identify it.");
        }

        try
        {
            var database = mongo.Client.GetDatabase(databaseName);
            var type = await CollectionTypeAsync(database, collectionName, cancellationToken).ConfigureAwait(false);
            var collection = database.GetCollection<BsonDocument>(collectionName);
            var document = await collection.Find(IdFilter(value), new FindOptions { Collation = Collation.Simple })
                .Limit(1).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (document is null)
            {
                return ItemEditErrors.Conflict;
            }

            var text = document.ToJson(Indented);
            var copy = document.DeepClone().AsBsonDocument;
            copy.Remove("_id");
            var reason = type switch
            {
                "view" => DocumentReadOnlyReason.View,
                "timeseries" => DocumentReadOnlyReason.TimeSeries,
                _ => Encoding.UTF8.GetByteCount(text) > MaxTextBytes ? DocumentReadOnlyReason.TooLarge : DocumentReadOnlyReason.None,
            };
            return new DocumentSnapshot(text, copy.ToJson(Indented), reason);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return MongoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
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
        ArgumentNullException.ThrowIfNull(session);
        if (session is not MongoDbSession mongo)
        {
            return MongoDbErrors.SessionMismatch;
        }

        if (!mongo.IsOpen)
        {
            return MongoDbErrors.SessionClosed;
        }

        if (mongo.ReadOnly)
        {
            return MongoDbErrors.ReadOnly;
        }

        if (change.Kind is DocumentChangeKind.CreateCollection or DocumentChangeKind.DropCollection)
        {
            return await ApplyCollectionAsync(mongo, objectId, change, cancellationToken).ConfigureAwait(false);
        }

        if (!MongoDbObjectId.TryParseCollection(objectId, out var databaseName, out var collectionName))
        {
            return MongoDbErrors.ObjectNotFound;
        }

        var planned = Plan(change);
        if (planned.IsFailure)
        {
            return planned.Error!;
        }

        if (!mongo.Client.Settings.WriteConcern.IsAcknowledged)
        {
            return MongoDbErrors.Unacknowledged;
        }

        var database = mongo.Client.GetDatabase(databaseName);
        try
        {
            // Read before the write: an error here means nothing was sent.
            var type = await CollectionTypeAsync(database, collectionName, cancellationToken).ConfigureAwait(false);
            if (type is "view" or "timeseries")
            {
                return Error.Unsupported("mongodb.unsupported", "Views and time series collections are read-only here.");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return MongoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }

        var collection = database.GetCollection<BsonDocument>(collectionName);
        var plan = planned.Value;
        try
        {
            switch (change.Kind)
            {
                case DocumentChangeKind.Insert:
                    await collection.InsertOneAsync(plan.Document!, cancellationToken: cancellationToken).ConfigureAwait(false);
                    return Unit.Value;
                case DocumentChangeKind.Delete:
                    var deleted = await collection.DeleteOneAsync(
                        plan.Filter!, new DeleteOptions { Collation = Collation.Simple }, cancellationToken).ConfigureAwait(false);
                    return deleted.DeletedCount == 1 ? Unit.Value : ItemEditErrors.Conflict;
                default:
                    var updated = await collection.UpdateOneAsync(
                        plan.Filter!, plan.Update!, new UpdateOptions { Collation = Collation.Simple }, cancellationToken).ConfigureAwait(false);
                    return updated.MatchedCount == 1 ? Unit.Value : ItemEditErrors.Conflict;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return MongoDbErrors.FromWrite(ex);
        }
    }

    // Creating and dropping a collection (ADR-MDA-084). The server treats both as done when there is nothing to do, so the
    // existence is checked first.
    private static async Task<Result<Unit>> ApplyCollectionAsync(
        MongoDbSession mongo, string objectId, DocumentChange change, CancellationToken cancellationToken)
    {
        var planned = Plan(change);
        if (planned.IsFailure)
        {
            return planned.Error!;
        }

        var creating = change.Kind == DocumentChangeKind.CreateCollection;
        string databaseName;
        string name;
        if (creating)
        {
            if (!MongoDbObjectId.TryParseDatabase(objectId, out databaseName))
            {
                return MongoDbErrors.ObjectNotFound;
            }

            name = change.Edited!;
        }
        else if (!MongoDbObjectId.TryParseCollection(objectId, out databaseName, out name) || name != change.Original)
        {
            return MongoDbErrors.ObjectNotFound;
        }

        if (databaseName is "admin" or "local" or "config")
        {
            return Error.Unsupported("mongodb.unsupported", "Collections of the server databases cannot be created or dropped here.");
        }

        if (!mongo.Client.Settings.WriteConcern.IsAcknowledged)
        {
            return MongoDbErrors.Unacknowledged;
        }

        var database = mongo.Client.GetDatabase(databaseName);
        try
        {
            var options = new ListCollectionsOptions { Filter = new BsonDocument("name", name) };
            using var cursor = await database.ListCollectionsAsync(options, cancellationToken).ConfigureAwait(false);
            var found = await cursor.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (creating && found is not null)
            {
                return ItemEditErrors.Rejected($"the collection {name} already exists.");
            }

            if (!creating && found is null)
            {
                return ItemEditErrors.Conflict;
            }

            if (!creating && found!.TryGetValue("type", out var type) && type.IsString && type.AsString == "view")
            {
                return Error.Unsupported("mongodb.unsupported", "Views cannot be dropped here.");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return MongoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }

        try
        {
            if (creating)
            {
                await database.CreateCollectionAsync(name, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await database.DropCollectionAsync(name, cancellationToken).ConfigureAwait(false);
            }

            return Unit.Value;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return MongoDbErrors.FromWrite(ex);
        }
    }

    private static bool IsCollectionName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 120 && name == name.Trim()
        && !name.StartsWith("system.", StringComparison.Ordinal) && !name.Contains('$', StringComparison.Ordinal)
        && !name.Contains('\0', StringComparison.Ordinal) && name[0] != '.' && name[^1] != '.';

    /// <summary>The fields, filter and update of a change; pure.</summary>
    internal static Result<DocumentPlan> Plan(DocumentChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (change.Kind is DocumentChangeKind.CreateCollection or DocumentChangeKind.DropCollection)
        {
            var creating = change.Kind == DocumentChangeKind.CreateCollection;
            var name = creating ? change.Edited : change.Original;
            return IsCollectionName(name)
                ? new DocumentPlan([new DocumentFieldChange("collection", creating ? null : name, creating ? name : null)], null, null, null)
                : Error.Validation("mongodb.collection_name_invalid", "The name of the collection is not valid.");
        }

        BsonDocument? original = null;
        BsonDocument? edited = null;
        if (change.Kind != DocumentChangeKind.Insert)
        {
            var parsed = Parse(change.Original);
            if (parsed.IsFailure)
            {
                return parsed.Error!;
            }

            original = parsed.Value;
            if (!original.Contains("_id"))
            {
                return Error.Validation("mongodb.document_id_invalid", "The document has no _id to identify it.");
            }
        }

        if (change.Kind != DocumentChangeKind.Delete)
        {
            var parsed = Parse(change.Edited);
            if (parsed.IsFailure)
            {
                return parsed.Error!;
            }

            edited = parsed.Value;
            if (Encoding.UTF8.GetByteCount(change.Edited!) > MaxTextBytes)
            {
                return Error.Validation("edit.value_too_large", "The document is above the edit limit of 1 MiB.");
            }
        }

        switch (change.Kind)
        {
            case DocumentChangeKind.Insert:
                return new DocumentPlan(
                    [.. edited!.Elements.Select(e => new DocumentFieldChange(e.Name, null, Show(e.Value)))], null, null, edited);
            case DocumentChangeKind.Delete:
                var all = new BsonDocument("$expr", new BsonDocument("$eq", new BsonArray { "$$ROOT", Literal(original!) }));
                return new DocumentPlan(
                    [.. original!.Elements.Select(e => new DocumentFieldChange(e.Name, Show(e.Value), null))],
                    new BsonDocument(IdFilter(original["_id"]).Concat(all)), null, null);
            default:
                return PlanUpdate(original!, edited!);
        }
    }

    private static Result<DocumentPlan> PlanUpdate(BsonDocument original, BsonDocument edited)
    {
        if (!edited.TryGetValue("_id", out var id) || !Same(original["_id"], id))
        {
            return Error.Validation("mongodb.id_cannot_change", "The _id of a document cannot change.");
        }

        var changes = new List<DocumentFieldChange>();
        var set = new BsonDocument();
        var unset = new BsonDocument();
        var conditions = new BsonArray();
        foreach (var element in edited.Elements)
        {
            var existed = original.TryGetValue(element.Name, out var before);
            if (element.Name == "_id" || (existed && Same(before!, element.Value)))
            {
                continue;
            }

            changes.Add(new DocumentFieldChange(element.Name, existed ? Show(before!) : null, Show(element.Value)));
            set.Add(element.Name, element.Value);
            conditions.AddRange(Conditions(element.Name, existed ? before : null));
        }

        foreach (var element in original.Elements.Where(e => !edited.Contains(e.Name)))
        {
            changes.Add(new DocumentFieldChange(element.Name, Show(element.Value), null));
            unset.Add(element.Name, string.Empty);
            conditions.AddRange(Conditions(element.Name, element.Value));
        }

        if (changes.Count == 0)
        {
            return Error.Validation("mongodb.no_changes", "Nothing changed: the order of fields alone is not saved.");
        }

        // A dot would name a nested field and "$" an operator: neither can be written safely here.
        if (changes.Any(c => c.Field.Length == 0 || c.Field[0] == '$' || c.Field.Contains('.', StringComparison.Ordinal)))
        {
            return Error.Validation("mongodb.field_not_editable", "A field whose name has a dot or starts with $ cannot be changed.");
        }

        var update = new BsonDocument();
        if (set.ElementCount > 0)
        {
            update.Add("$set", set);
        }

        if (unset.ElementCount > 0)
        {
            update.Add("$unset", unset);
        }

        var filter = new BsonDocument(IdFilter(original["_id"]).Concat(new BsonDocument("$expr", new BsonDocument("$and", conditions))));
        return new DocumentPlan(changes, filter, update, null);
    }

    // The aggregation comparison is strict about arrays, and $type tells int from long and null from absent.
    private static IEnumerable<BsonValue> Conditions(string field, BsonValue? before)
    {
        BsonValue reference = "$" + field;
        yield return new BsonDocument("$eq", new BsonArray { new BsonDocument("$type", reference), before is null ? "missing" : TypeAlias(before.BsonType) });
        if (before is not null)
        {
            yield return new BsonDocument("$eq", new BsonArray { reference, Literal(before) });
        }
    }

    private static BsonDocument Literal(BsonValue value) => new("$literal", value);

    private static BsonDocument IdFilter(BsonValue id) => new("_id", new BsonDocument("$eq", id));

    private static string TypeAlias(BsonType type) => type switch
    {
        BsonType.Double => "double",
        BsonType.String => "string",
        BsonType.Document => "object",
        BsonType.Array => "array",
        BsonType.Binary => "binData",
        BsonType.Undefined => "undefined",
        BsonType.ObjectId => "objectId",
        BsonType.Boolean => "bool",
        BsonType.DateTime => "date",
        BsonType.Null => "null",
        BsonType.RegularExpression => "regex",
        BsonType.JavaScript => "javascript",
        BsonType.Symbol => "symbol",
        BsonType.JavaScriptWithScope => "javascriptWithScope",
        BsonType.Int32 => "int",
        BsonType.Timestamp => "timestamp",
        BsonType.Int64 => "long",
        BsonType.Decimal128 => "decimal",
        BsonType.MinKey => "minKey",
        BsonType.MaxKey => "maxKey",
        _ => type.ToString(),
    };

    // BsonValue.Equals treats 5, 5L and 5.0 as equal; the bytes do not.
    private static bool Same(BsonValue a, BsonValue b) =>
        new BsonDocument("v", a).ToBson().AsSpan().SequenceEqual(new BsonDocument("v", b).ToBson());

    private static string Show(BsonValue value)
    {
        var text = new BsonDocument("v", value).ToJson(Compact);
        return text[(text.IndexOf(':', StringComparison.Ordinal) + 1)..^1].Trim();
    }

    /// <summary>Reads one Extended JSON document and nothing after it; repeated field names are refused.</summary>
    internal static Result<BsonDocument> Parse(string? text)
    {
        var invalid = Error.Validation("mongodb.document_invalid", "The text is not one valid JSON document.");
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextBytes * 2)
        {
            return invalid;
        }

        try
        {
            using var reader = new JsonReader(text);
            var context = BsonDeserializationContext.CreateRoot(reader);
            var document = BsonDocumentSerializer.Instance.Deserialize(context);
            return reader.IsAtEndOfFile() ? document : invalid;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException or OverflowException or BsonException or IOException)
        {
            return invalid;
        }
    }

    private static async Task<string> CollectionTypeAsync(IMongoDatabase database, string name, CancellationToken cancellationToken)
    {
        var options = new ListCollectionsOptions { Filter = new BsonDocument("name", name) };
        using var cursor = await database.ListCollectionsAsync(options, cancellationToken).ConfigureAwait(false);
        var found = await cursor.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return found is not null && found.TryGetValue("type", out var type) && type.IsString ? type.AsString : "collection";
    }
}

/// <summary>What a change writes: the fields to show, and the command pieces.</summary>
internal sealed record DocumentPlan(
    IReadOnlyList<DocumentFieldChange> Fields, BsonDocument? Filter, BsonDocument? Update, BsonDocument? Document);
