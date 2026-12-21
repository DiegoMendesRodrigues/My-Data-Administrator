using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>
/// Official Couchbase connector over the cluster manager and query HTTP services (ADR-MDA-036; no package). Read-only: buckets, scopes,
/// collections, inferred fields and one SQL++ <c>SELECT</c> at a time.
/// </summary>
public sealed class CouchbaseConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "couchbase";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    private const string ReadOnlyNote = "The Couchbase connector is read-only (ADR-MDA-036).";

    private readonly CouchbaseQueryExecutor _executor = new();
    private readonly CouchbaseUnsupportedProviders _unsupported = new();

    /// <summary>Creates the connector.</summary>
    public CouchbaseConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(Id, "Couchbase", "Document", Version, ["windows", "linux"], [nameof(AuthenticationKind.None), nameof(AuthenticationKind.UsernamePassword)]);
        ConnectionFactory = new CouchbaseConnectionFactory(timeProvider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; } = new CouchbaseMetadataProvider();

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor => _executor;

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new CouchbaseBrowseProvider();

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
    public ITypeMapper TypeMapper { get; } = new CouchbaseTypeMapper();

    /// <inheritdoc />
    public CapabilityManifest GetManifest(ConnectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new CapabilityManifest(
            Descriptor.Id,
            Version,
            ServerVersion: null,
            [
                new(CapabilityKeys.QueryExecute, CapabilityState.ReadOnly, "Only SELECT statements, refused before they leave the process and sent with readonly:true so the query service refuses writes too."),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.Transactions, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Buckets, scopes and collections; fields are inferred from a sample of 100 documents and need a usable index on the collection. Indexes are not listed."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported, "Collections have no create script."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Paged by offset in document key order (the _id column); needs a usable index; nested values appear as JSON."),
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

/// <summary>Registration of the Couchbase connector.</summary>
public static class CouchbaseServiceCollectionExtensions
{
    /// <summary>Registers <see cref="CouchbaseConnector"/> (stateless singleton).</summary>
    public static IServiceCollection AddMdaCouchbaseConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, CouchbaseConnector>();
    }
}
