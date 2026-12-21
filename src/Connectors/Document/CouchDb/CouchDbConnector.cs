using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>
/// Official CouchDB connector over the HTTP API (ADR-MDA-034; no package). Read-only: databases, inferred fields, Mango indexes and
/// documents, read with a JSON command (<c>find</c> and <c>countDocuments</c>, as in the MongoDB connector).
/// </summary>
public sealed class CouchDbConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "couchdb";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    private const string ReadOnlyNote = "The CouchDB connector is read-only (ADR-MDA-034).";

    private readonly CouchDbQueryExecutor _executor = new();
    private readonly CouchDbUnsupportedProviders _unsupported = new();

    /// <summary>Creates the connector.</summary>
    public CouchDbConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(Id, "CouchDB", "Document", Version, ["windows", "linux"], [nameof(AuthenticationKind.None), nameof(AuthenticationKind.UsernamePassword)]);
        ConnectionFactory = new CouchDbConnectionFactory(timeProvider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; } = new CouchDbMetadataProvider();

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor => _executor;

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new CouchDbBrowseProvider();

    /// <inheritdoc />
    public IDataEditProvider DataEditor => _unsupported;

    /// <inheritdoc />
    public IAdminActionProvider AdminActions => _unsupported;

    /// <inheritdoc />
    public ISchemaReader SchemaReader => _unsupported;

    /// <inheritdoc />
    public IStreamingQueryExecutor StreamingExecutor => _executor;

    /// <inheritdoc />
    public ISqlLiteralFormatter LiteralFormatter => _unsupported;

    /// <inheritdoc />
    public ICapabilityProvider CapabilityProvider => this;

    /// <inheritdoc />
    public ITypeMapper TypeMapper { get; } = new CouchDbTypeMapper();

    /// <inheritdoc />
    public CapabilityManifest GetManifest(ConnectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new CapabilityManifest(
            Descriptor.Id,
            Version,
            ServerVersion: null,
            [
                new(CapabilityKeys.QueryExecute, CapabilityState.ReadOnly, "Only find and countDocuments, written as a JSON command (Mango); no SQL."),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.Transactions, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Databases are listed as collections of documents; fields are inferred from a sample of 100 documents. Without an administrator, name the database in the profile."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported, "Databases have no create script."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Paged by offset in _id order; sorting needs a Mango index on the field; nested values appear as JSON."),
                new(CapabilityKeys.SchemaRead, CapabilityState.Unsupported, "The connector has no relational structure to read."),
                new(CapabilityKeys.DataTransfer, CapabilityState.Unsupported, "The connector is read-only and has no tables to write."),
                new(CapabilityKeys.SchemaSync, CapabilityState.Unsupported, "The connector has no relational structure to change."),
                new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Unsupported, "The connector has no DDL."),
                new(CapabilityKeys.DataEdit, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.DataExport, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.DataImport, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminTableCreate, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminTableRename, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminTableTruncate, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminTableDrop, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminIndexCreate, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminIndexDrop, CapabilityState.Unsupported, ReadOnlyNote),
            ]);
    }
}

/// <summary>Registration of the CouchDB connector.</summary>
public static class CouchDbServiceCollectionExtensions
{
    /// <summary>Registers <see cref="CouchDbConnector"/> (stateless singleton).</summary>
    public static IServiceCollection AddMdaCouchDbConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, CouchDbConnector>();
    }
}
