using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>
/// Official Cassandra connector over the DataStax driver (ADR-MDA-035). Read-only: keyspaces, tables, materialized views, columns and
/// indexes, and one CQL <c>SELECT</c> at a time.
/// </summary>
public sealed class CassandraConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "cassandra";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    private const string ReadOnlyNote = "The Cassandra connector is read-only (ADR-MDA-035).";

    private readonly CassandraQueryExecutor _executor = new();
    private readonly CassandraUnsupportedProviders _unsupported = new();

    /// <summary>Creates the connector.</summary>
    public CassandraConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(Id, "Cassandra", "Distributed", Version, ["windows", "linux"], [nameof(AuthenticationKind.None), nameof(AuthenticationKind.UsernamePassword)]);
        ConnectionFactory = new CassandraConnectionFactory(timeProvider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; } = new CassandraMetadataProvider();

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor => _executor;

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new CassandraBrowseProvider();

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
    public ITypeMapper TypeMapper { get; } = new CassandraTypeMapper();

    /// <inheritdoc />
    public CapabilityManifest GetManifest(ConnectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new CapabilityManifest(
            Descriptor.Id,
            Version,
            ServerVersion: null,
            [
                new(CapabilityKeys.QueryExecute, CapabilityState.ReadOnly, "Only SELECT statements; the connector refuses anything else before it reaches the driver."),
                new(CapabilityKeys.QueryCancel, CapabilityState.Partial, "The call stops waiting at once; the server finishes the query."),
                new(CapabilityKeys.Transactions, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Keyspaces, tables, materialized views, columns (partition and clustering keys marked) and secondary indexes."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported, "The create script is not rebuilt from the driver metadata."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Paged by skipping rows; equals and comparison filters use ALLOW FILTERING; no sort; collections appear as JSON."),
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

/// <summary>Registration of the Cassandra connector.</summary>
public static class CassandraServiceCollectionExtensions
{
    /// <summary>Registers <see cref="CassandraConnector"/> (stateless singleton).</summary>
    public static IServiceCollection AddMdaCassandraConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, CassandraConnector>();
    }
}
