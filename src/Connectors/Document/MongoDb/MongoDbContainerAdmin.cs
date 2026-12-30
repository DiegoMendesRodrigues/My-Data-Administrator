using System.Text;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// Databases, collections, indexes, views and validators (ADR-MDA-096, ADR-MDA-097). Every name is checked, definitions
/// accept only a closed list of keys, the existence is read before the write and the write is sent once.
/// </summary>
internal sealed class MongoDbContainerAdmin(IReadOnlySet<ContainerActionKind> actions) : IContainerAdminProvider
{
    private const int MaxDefinitionLength = 256 * 1024;

    private static readonly string[] IndexOptions =
        ["name", "unique", "sparse", "expireAfterSeconds", "partialFilterExpression", "collation", "hidden"];

    // Operators that run code on the server or write elsewhere.
    private static readonly HashSet<string> Forbidden = new(StringComparer.Ordinal)
    {
        "$out", "$merge", "$function", "$accumulator", "$where",
    };

    private static readonly JsonWriterSettings Indented = new() { OutputMode = JsonOutputMode.RelaxedExtendedJson, Indent = true };

    public IReadOnlySet<ContainerActionKind> Actions => actions;

    public Result<ContainerPlan> Plan(ContainerAction action)
    {
        var built = Build(action);
        return built.IsFailure ? built.Error! : new ContainerPlan(built.Value.Command.ToJson(Indented), Notes(action.Kind));
    }

    public async Task<Result<string>> ReadDefinitionAsync(
        IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (session is not MongoDbSession mongo)
        {
            return MongoDbErrors.SessionMismatch;
        }

        if (action.Kind is not (ContainerActionKind.EditView or ContainerActionKind.EditValidator)
            || !MongoDbObjectId.TryParseCollection(action.ObjectId, out var database, out var name))
        {
            return MongoDbErrors.ObjectNotFound;
        }

        try
        {
            var found = await FindAsync(mongo.Client.GetDatabase(database), name, cancellationToken).ConfigureAwait(false);
            if (found is null)
            {
                return MongoDbErrors.ObjectNotFound;
            }

            var options = found.GetValue("options", new BsonDocument()).AsBsonDocument;
            var definition = action.Kind == ContainerActionKind.EditView
                ? new BsonDocument { { "viewOn", options.GetValue("viewOn", "") }, { "pipeline", options.GetValue("pipeline", new BsonArray()) } }
                : new BsonDocument
                {
                    { "validator", options.GetValue("validator", new BsonDocument()) },
                    { "validationLevel", options.GetValue("validationLevel", "strict") },
                    { "validationAction", options.GetValue("validationAction", "error") },
                };
            return definition.ToJson(Indented);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return MongoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public async Task<Result<Unit>> ApplyAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken)
    {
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

        var built = Build(action);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (!mongo.Client.Settings.WriteConcern.IsAcknowledged)
        {
            return MongoDbErrors.Unacknowledged;
        }

        var target = built.Value;
        var database = mongo.Client.GetDatabase(target.Database);
        try
        {
            // Reads only: an error here means nothing was sent. The server takes some of these as done when there is
            // nothing to do, so the existence is checked first.
            var checkedError = await CheckAsync(mongo, database, action.Kind, target, cancellationToken).ConfigureAwait(false);
            if (checkedError is not null)
            {
                return checkedError;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return MongoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }

        try
        {
            await SendAsync(mongo, database, action.Kind, target, cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return MongoDbErrors.FromWrite(ex);
        }
    }

    private static async Task<Error?> CheckAsync(
        MongoDbSession mongo, IMongoDatabase database, ContainerActionKind kind, Target target, CancellationToken cancellationToken)
    {
        if (kind is ContainerActionKind.CreateDatabase or ContainerActionKind.DropDatabase)
        {
            using var names = await mongo.Client.ListDatabaseNamesAsync(cancellationToken).ConfigureAwait(false);
            var exists = (await names.ToListAsync(cancellationToken).ConfigureAwait(false)).Contains(target.Database, StringComparer.Ordinal);
            return (kind, exists) switch
            {
                (ContainerActionKind.CreateDatabase, true) => ItemEditErrors.Rejected($"the database {target.Database} already exists."),
                (ContainerActionKind.DropDatabase, false) => ItemEditErrors.Conflict,
                _ => null,
            };
        }

        var found = await FindAsync(database, target.Container, cancellationToken).ConfigureAwait(false);
        var isView = found is not null && found.TryGetValue("type", out var type) && type.IsString && type.AsString == "view";
        if (kind is ContainerActionKind.CreateContainer or ContainerActionKind.CreateView)
        {
            return found is null ? null : ItemEditErrors.Rejected($"the collection or view {target.Container} already exists.");
        }

        if (found is null)
        {
            return ItemEditErrors.Conflict;
        }

        if (kind == ContainerActionKind.EditView)
        {
            return isView ? null : ItemEditErrors.Conflict;
        }

        if (isView && kind != ContainerActionKind.DropContainer)
        {
            return Error.Unsupported("mongodb.unsupported", "This is not possible on a view.");
        }

        if (kind == ContainerActionKind.RenameContainer
            && await FindAsync(database, target.Name!, cancellationToken).ConfigureAwait(false) is not null)
        {
            return ItemEditErrors.Rejected($"the collection {target.Name} already exists.");
        }

        if (kind is ContainerActionKind.CreateIndex or ContainerActionKind.DropIndex)
        {
            using var cursor = await database.GetCollection<BsonDocument>(target.Container).Indexes
                .ListAsync(cancellationToken).ConfigureAwait(false);
            var exists = (await cursor.ToListAsync(cancellationToken).ConfigureAwait(false))
                .Any(i => i.GetValue("name", "").ToString() == target.Name);
            return (kind, exists) switch
            {
                (ContainerActionKind.CreateIndex, true) => ItemEditErrors.Rejected($"the index {target.Name} already exists."),
                (ContainerActionKind.DropIndex, false) => ItemEditErrors.Conflict,
                _ => null,
            };
        }

        return null;
    }

    private static async Task SendAsync(
        MongoDbSession mongo, IMongoDatabase database, ContainerActionKind kind, Target target, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case ContainerActionKind.CreateDatabase:
            case ContainerActionKind.CreateContainer:
                await database.CreateCollectionAsync(target.Container, cancellationToken: cancellationToken).ConfigureAwait(false);
                break;
            case ContainerActionKind.DropDatabase:
                await mongo.Client.DropDatabaseAsync(target.Database, cancellationToken).ConfigureAwait(false);
                break;
            case ContainerActionKind.DropContainer:
                await database.DropCollectionAsync(target.Container, cancellationToken).ConfigureAwait(false);
                break;
            case ContainerActionKind.RenameContainer:
                await database.RenameCollectionAsync(
                    target.Container, target.Name!, new RenameCollectionOptions { DropTarget = false }, cancellationToken).ConfigureAwait(false);
                break;
            case ContainerActionKind.DropIndex:
                await database.GetCollection<BsonDocument>(target.Container).Indexes.DropOneAsync(target.Name!, cancellationToken).ConfigureAwait(false);
                break;
            default:
                // createIndexes, create with viewOn and collMod: the command shown in the preview is the one sent.
                await database.RunCommandAsync<BsonDocument>(target.Command, cancellationToken: cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    private static ContainerNote[] Notes(ContainerActionKind kind) => kind switch
    {
        ContainerActionKind.CreateView or ContainerActionKind.EditView or ContainerActionKind.EditValidator => [ContainerNote.ServerSideLogic],
        ContainerActionKind.CreateIndex => [ContainerNote.MayBeSlow],
        _ => [],
    };

    /// <summary>Checks the action and writes its command; pure.</summary>
    internal static Result<Target> Build(ContainerAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var notFound = MongoDbErrors.ObjectNotFound;
        string database;
        var container = string.Empty;
        var name = action.Name;
        switch (action.Kind)
        {
            case ContainerActionKind.CreateDatabase:
                if (!IsDatabaseName(name))
                {
                    return InvalidName("database");
                }

                database = name!;
                container = action.Definition?.Trim() ?? string.Empty;
                if (!IsCollectionName(container))
                {
                    return Error.Validation("mongodb.first_collection_required", "A database needs the name of its first collection.");
                }

                break;
            case ContainerActionKind.DropDatabase:
            case ContainerActionKind.CreateContainer:
            case ContainerActionKind.CreateView:
                if (!MongoDbObjectId.TryParseDatabase(action.ObjectId, out database))
                {
                    return notFound;
                }

                if (action.Kind != ContainerActionKind.DropDatabase)
                {
                    if (!IsCollectionName(name))
                    {
                        return InvalidName("collection");
                    }

                    container = name!;
                }

                break;
            case ContainerActionKind.DropIndex:
                if (!MongoDbObjectId.TryParseIndex(action.ObjectId, out database, out container, out var index))
                {
                    return notFound;
                }

                if (index == "_id_")
                {
                    return Error.Unsupported("mongodb.unsupported", "The index of _id cannot be removed.");
                }

                name = index;
                break;
            case ContainerActionKind.DropContainer:
            case ContainerActionKind.RenameContainer:
            case ContainerActionKind.CreateIndex:
            case ContainerActionKind.EditView:
            case ContainerActionKind.EditValidator:
                if (!MongoDbObjectId.TryParseCollection(action.ObjectId, out database, out container))
                {
                    return notFound;
                }

                if (action.Kind == ContainerActionKind.RenameContainer && (!IsCollectionName(name) || name == container))
                {
                    return InvalidName("collection");
                }

                break;
            default:
                return Error.Unsupported("mongodb.unsupported", "The MongoDB connector does not do this.");
        }

        if (database is "admin" or "local" or "config")
        {
            return Error.Unsupported("mongodb.unsupported", "The server databases cannot be changed here.");
        }

        if (container.StartsWith("system.", StringComparison.Ordinal))
        {
            return Error.Unsupported("mongodb.unsupported", "System collections cannot be changed here.");
        }

        var command = Command(action, database, container, name);
        return command.IsFailure ? command.Error! : new Target(database, container, command.Value.Name, command.Value.Command);
    }

    private static Result<(string? Name, BsonDocument Command)> Command(ContainerAction action, string database, string container, string? name)
    {
        switch (action.Kind)
        {
            case ContainerActionKind.CreateDatabase:
            case ContainerActionKind.CreateContainer:
                return (name, new BsonDocument { { "create", container }, { "$db", database } });
            case ContainerActionKind.DropDatabase:
                return (name, new BsonDocument { { "dropDatabase", 1 }, { "$db", database } });
            case ContainerActionKind.DropContainer:
                return (name, new BsonDocument { { "drop", container }, { "$db", database } });
            case ContainerActionKind.RenameContainer:
                return (name, new BsonDocument { { "renameCollection", database + "." + container }, { "to", database + "." + name }, { "dropTarget", false } });
            case ContainerActionKind.DropIndex:
                return (name, new BsonDocument { { "dropIndexes", container }, { "index", name }, { "$db", database } });
        }

        var parsed = Definition(action.Definition);
        if (parsed.IsFailure)
        {
            return parsed.Error!;
        }

        var definition = parsed.Value;
        switch (action.Kind)
        {
            case ContainerActionKind.CreateIndex:
                return Index(definition, container);
            case ContainerActionKind.CreateView:
            case ContainerActionKind.EditView:
                if (!OnlyKeys(definition, "viewOn", "pipeline")
                    || !definition.TryGetValue("viewOn", out var on) || !on.IsString || !IsCollectionName(on.AsString)
                    || !definition.TryGetValue("pipeline", out var pipeline) || !pipeline.IsBsonArray
                    || pipeline.AsBsonArray.Any(s => !s.IsBsonDocument))
                {
                    return Error.Validation("mongodb.definition_invalid", "A view is written as {\"viewOn\": \"collection\", \"pipeline\": [ ... ]}.");
                }

                var verb = action.Kind == ContainerActionKind.CreateView ? "create" : "collMod";
                return (name, new BsonDocument { { verb, container }, { "viewOn", on }, { "pipeline", pipeline } });
            default:
                if (!OnlyKeys(definition, "validator", "validationLevel", "validationAction")
                    || !definition.TryGetValue("validator", out var validator) || !validator.IsBsonDocument
                    || !OneOf(definition, "validationLevel", "off", "strict", "moderate")
                    || !OneOf(definition, "validationAction", "error", "warn"))
                {
                    return Error.Validation(
                        "mongodb.definition_invalid",
                        "A validator is written as {\"validator\": { ... }, \"validationLevel\": \"strict\", \"validationAction\": \"error\"}.");
                }

                var modify = new BsonDocument("collMod", container);
                modify.AddRange(definition.Elements);
                return (name, modify);
        }
    }

    private static Result<(string? Name, BsonDocument Command)> Index(BsonDocument definition, string container)
    {
        var invalid = Error.Validation(
            "mongodb.definition_invalid",
            "An index is written as {\"keys\": {\"field\": 1}, \"name\": \"...\"}; keys take 1, -1, \"text\", \"2dsphere\" or \"hashed\".");
        if (!definition.TryGetValue("keys", out var keys) || !keys.IsBsonDocument || keys.AsBsonDocument.ElementCount == 0
            || !OnlyKeys(definition, ["keys", .. IndexOptions]))
        {
            return invalid;
        }

        foreach (var key in keys.AsBsonDocument.Elements)
        {
            var value = key.Value;
            var valid = key.Name.Length > 0 && key.Name[0] != '$'
                && ((value.IsNumeric && value.ToDouble() is 1 or -1)
                    || (value.IsString && value.AsString is "text" or "2dsphere" or "hashed"));
            if (!valid)
            {
                return invalid;
            }
        }

        var index = new BsonDocument("key", keys);
        var name = definition.TryGetValue("name", out var given) && given.IsString && !string.IsNullOrWhiteSpace(given.AsString)
            ? given.AsString
            : string.Join('_', keys.AsBsonDocument.Elements.Select(k => k.Name + "_" + k.Value));
        if (name == "*" || name == "_id_" || name.Length > 120 || name.Contains('\0', StringComparison.Ordinal))
        {
            return InvalidName("index");
        }

        index.Add("name", name);
        index.AddRange(definition.Elements.Where(e => e.Name is not ("keys" or "name")));
        return (name, new BsonDocument { { "createIndexes", container }, { "indexes", new BsonArray { index } } });
    }

    private static Result<BsonDocument> Definition(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > MaxDefinitionLength)
        {
            return Error.Validation("mongodb.definition_invalid", "Write the definition as one JSON document of up to 256 KiB.");
        }

        var parsed = MongoDbDocumentEditor.Parse(text);
        if (parsed.IsFailure)
        {
            return Error.Validation("mongodb.definition_invalid", "Write the definition as one JSON document of up to 256 KiB.");
        }

        return HasForbidden(parsed.Value)
            ? Error.Validation("mongodb.definition_forbidden", "$out, $merge, $function, $accumulator and $where are not allowed.")
            : parsed.Value;
    }

    private static bool HasForbidden(BsonValue value) => value switch
    {
        BsonDocument document => document.Elements.Any(e => Forbidden.Contains(e.Name) || HasForbidden(e.Value)),
        BsonArray array => array.Any(HasForbidden),
        BsonJavaScript => true,
        _ => false,
    };

    private static bool OnlyKeys(BsonDocument document, params string[] keys) => document.Names.All(keys.Contains);

    private static bool OneOf(BsonDocument document, string key, params string[] values) =>
        !document.TryGetValue(key, out var value) || (value.IsString && values.Contains(value.AsString));

    private static Error InvalidName(string what) =>
        Error.Validation($"mongodb.{what}_name_invalid", $"The name of the {what} is not valid.");

    private static bool IsDatabaseName(string? name) =>
        !string.IsNullOrEmpty(name) && name.Length <= 63 && name.IndexOfAny(['/', '\\', '.', ' ', '"', '$', '*', '<', '>', ':', '|', '?', '\0']) < 0;

    internal static bool IsCollectionName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 120 && name == name.Trim()
        && !name.StartsWith("system.", StringComparison.Ordinal) && !name.Contains('$', StringComparison.Ordinal)
        && !name.Contains('\0', StringComparison.Ordinal) && name[0] != '.' && name[^1] != '.';

    private static async Task<BsonDocument?> FindAsync(IMongoDatabase database, string name, CancellationToken cancellationToken)
    {
        var options = new ListCollectionsOptions { Filter = new BsonDocument("name", name) };
        using var cursor = await database.ListCollectionsAsync(options, cancellationToken).ConfigureAwait(false);
        return await cursor.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A checked action: where it acts, the new or removed name and the command.</summary>
    internal sealed record Target(string Database, string Container, string? Name, BsonDocument Command);
}
