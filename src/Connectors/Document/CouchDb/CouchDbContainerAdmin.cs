using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>
/// Databases, Mango indexes and design documents (ADR-MDA-096, ADR-MDA-099). A database is the container of CouchDB, so it is
/// created and removed here; a design document is offered as a view, because its code runs on the server.
/// </summary>
internal sealed class CouchDbContainerAdmin : IContainerAdminProvider
{
    private const int MaxDefinitionBytes = 1024 * 1024;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public IReadOnlySet<ContainerActionKind> Actions { get; } = new HashSet<ContainerActionKind>
    {
        ContainerActionKind.CreateDatabase, ContainerActionKind.DropDatabase, ContainerActionKind.CreateIndex,
        ContainerActionKind.DropIndex, ContainerActionKind.CreateView, ContainerActionKind.EditView, ContainerActionKind.DropContainer,
    };

    public IReadOnlyCollection<DatabaseObjectKind?> TargetsOf(ContainerActionKind kind) => kind switch
    {
        ContainerActionKind.CreateDatabase => [null],
        ContainerActionKind.DropIndex => [DatabaseObjectKind.Index],
        ContainerActionKind.EditView or ContainerActionKind.DropContainer => [DatabaseObjectKind.View],
        _ => [DatabaseObjectKind.Table],
    };

    public Result<ContainerPlan> Plan(ContainerAction action)
    {
        var built = Build(action);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var request = built.Value;
        IReadOnlyList<ContainerNote> notes = action.Kind switch
        {
            ContainerActionKind.CreateView or ContainerActionKind.EditView => [ContainerNote.ServerSideLogic],
            ContainerActionKind.CreateIndex => [ContainerNote.MayBeSlow],
            _ => [],
        };
        var command = request.Method.Method + " /" + request.Path + (request.Body is null ? string.Empty : "\n" + request.Body);
        return new ContainerPlan(command, notes);
    }

    public async Task<Result<string>> ReadDefinitionAsync(
        IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (session is not CouchDbSession couch)
        {
            return CouchDbErrors.SessionMismatch;
        }

        if (!CouchDbObjectId.TryParseChild(action.ObjectId, "view", out var database, out var name)
            || CouchDbNames.DocumentPath(database, "_design/" + name) is not { } path)
        {
            return CouchDbErrors.ObjectNotFound;
        }

        var response = await CouchDbHttp.GetAsync(couch.Client, path, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.Error!;
        }

        using (response.Value)
        {
            return JsonObject.Create(response.Value.RootElement.Clone())!.ToJsonString(Indented);
        }
    }

    public async Task<Result<Unit>> ApplyAsync(IDatabaseSession session, ContainerAction action, CancellationToken cancellationToken)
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

        var built = Build(action);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var request = built.Value;
        var path = request.Path;

        // Removing an index or a design document needs what only the server knows; an error here means nothing was sent.
        if (action.Kind == ContainerActionKind.DropIndex)
        {
            var found = await IndexDocumentAsync(couch, request.Database, request.Name!, cancellationToken).ConfigureAwait(false);
            if (found.IsFailure)
            {
                return found.Error!;
            }

            path = Uri.EscapeDataString(request.Database) + "/_index/" + Uri.EscapeDataString(found.Value["_design/".Length..])
                + "/json/" + Uri.EscapeDataString(request.Name!);
        }
        else if (action.Kind == ContainerActionKind.DropContainer)
        {
            var document = await CouchDbHttp.GetAsync(couch.Client, path, cancellationToken).ConfigureAwait(false);
            if (document.IsFailure)
            {
                return document.Error!.Code == "couchdb.not_found" ? ItemEditErrors.Conflict : document.Error!;
            }

            using (document.Value)
            {
                path += "?rev=" + Uri.EscapeDataString(document.Value.RootElement.GetProperty("_rev").GetString()!);
            }
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        return await CouchDbHttp.WriteAsync(couch.Client, request.Method, path, request.Body, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Result<string>> IndexDocumentAsync(
        CouchDbSession couch, string database, string name, CancellationToken cancellationToken)
    {
        var response = await CouchDbHttp.GetAsync(couch.Client, Uri.EscapeDataString(database) + "/_index", cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.Error!;
        }

        using (response.Value)
        {
            foreach (var index in response.Value.RootElement.GetProperty("indexes").EnumerateArray())
            {
                if (index.GetProperty("name").GetString() == name && index.TryGetProperty("ddoc", out var document)
                    && document.ValueKind == JsonValueKind.String && document.GetString() is { } id
                    && id.StartsWith("_design/", StringComparison.Ordinal) && CouchDbNames.IsSegment(id["_design/".Length..]))
                {
                    return id;
                }
            }
        }

        return ItemEditErrors.Conflict;
    }

    /// <summary>Checks an action and writes its request; pure.</summary>
    internal static Result<CouchRequest> Build(ContainerAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var invalidName = Error.Validation("couchdb.name_invalid", "The name is not valid: a database takes lowercase letters, digits and _$()+-, starting with a letter.");
        var definition = Error.Validation("couchdb.definition_invalid", "Write the definition as one JSON document of up to 1 MiB.");
        switch (action.Kind)
        {
            case ContainerActionKind.CreateDatabase:
                return CouchDbNames.IsDatabase(action.Name)
                    ? new CouchRequest(HttpMethod.Put, Uri.EscapeDataString(action.Name!), null, action.Name!, null)
                    : invalidName;
            case ContainerActionKind.DropDatabase:
                return CouchDbObjectId.TryParseDatabase(action.ObjectId, out var dropped) && CouchDbNames.IsDatabase(dropped)
                    ? new CouchRequest(HttpMethod.Delete, Uri.EscapeDataString(dropped), null, dropped, null)
                    : CouchDbErrors.ObjectNotFound;
            case ContainerActionKind.DropIndex:
                return CouchDbObjectId.TryParseChild(action.ObjectId, "index", out var indexed, out var index)
                    && CouchDbNames.IsDatabase(indexed) && CouchDbNames.IsSegment(index) && index != "_all_docs"
                        ? new CouchRequest(HttpMethod.Delete, Uri.EscapeDataString(indexed) + "/_index", null, indexed, index)
                        : Error.Unsupported("couchdb.unsupported", "This index cannot be removed.");
            case ContainerActionKind.DropContainer:
                return CouchDbObjectId.TryParseChild(action.ObjectId, "view", out var owner, out var view)
                    && CouchDbNames.DocumentPath(owner, "_design/" + view) is { } gone
                        ? new CouchRequest(HttpMethod.Delete, gone, null, owner, view)
                        : CouchDbErrors.ObjectNotFound;
            case ContainerActionKind.CreateIndex:
                if (!CouchDbObjectId.TryParseDatabase(action.ObjectId, out var target) || !CouchDbNames.IsDatabase(target))
                {
                    return CouchDbErrors.ObjectNotFound;
                }

                if (Parse(action.Definition) is not { } wanted
                    || wanted.Any(p => p.Key is not ("index" or "name" or "type"))
                    || wanted["index"] is not JsonObject shape || shape["fields"] is not JsonArray { Count: > 0 }
                    || (wanted["type"] is { } type && type.ToJsonString() != "\"json\""))
                {
                    return definition;
                }

                return new CouchRequest(HttpMethod.Post, Uri.EscapeDataString(target) + "/_index", wanted.ToJsonString(), target, null);
            case ContainerActionKind.CreateView:
            case ContainerActionKind.EditView:
                string database;
                string name;
                if (action.Kind == ContainerActionKind.CreateView)
                {
                    if (!CouchDbObjectId.TryParseDatabase(action.ObjectId, out database) || !CouchDbNames.IsSegment(action.Name))
                    {
                        return invalidName;
                    }

                    name = action.Name!;
                }
                else if (!CouchDbObjectId.TryParseChild(action.ObjectId, "view", out database, out name))
                {
                    return CouchDbErrors.ObjectNotFound;
                }

                if (CouchDbNames.DocumentPath(database, "_design/" + name) is not { } path || Parse(action.Definition) is not { } design)
                {
                    return definition;
                }

                // The id comes from the path; creating never carries a revision, so it cannot replace a design document.
                design.Remove("_id");
                if (action.Kind == ContainerActionKind.CreateView)
                {
                    design.Remove("_rev");
                }
                else if (design["_rev"] is null)
                {
                    return Error.Validation("couchdb.definition_invalid", "Keep the _rev that was read: it stops overwriting a newer version.");
                }

                return new CouchRequest(HttpMethod.Put, path, design.ToJsonString(), database, name);
            default:
                return Error.Unsupported("couchdb.unsupported", "CouchDB does not do this.");
        }
    }

    private static JsonObject? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > MaxDefinitionBytes)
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

    /// <summary>One request of a checked action.</summary>
    internal sealed record CouchRequest(HttpMethod Method, string Path, string? Body, string Database, string? Name);
}
