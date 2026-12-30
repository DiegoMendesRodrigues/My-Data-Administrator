using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Common;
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

    private const string ReadOnlyNote = "Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).";

    private static readonly CassandraAccessEditor Access = new();

    private static readonly CassandraDocumentEditor Editor = new();

    private static readonly CassandraContainerAdmin Admin = new();

    private readonly CassandraQueryExecutor _executor = new();
    private readonly UnsupportedWriteProviders _unsupported = new("Cassandra", CassandraErrors.Unsupported);

    /// <summary>Creates the connector.</summary>
    public CassandraConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(Id, "Cassandra", "Distributed", Version, ["windows", "linux"], [nameof(AuthenticationKind.None), nameof(AuthenticationKind.UsernamePassword)], Tls: TlsSupport.OnOff);
        ConnectionFactory = new CassandraConnectionFactory(timeProvider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [SchemaFolder.Tables, SchemaFolder.Indexes, SchemaFolder.MaterializedViews, SchemaFolder.DataTypes, SchemaFolder.Aggregates];

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; } = new CassandraMetadataProvider();

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor => _executor;

    /// <inheritdoc />
    public ICatalogProvider? Catalog => _catalog ??= CassandraCatalog.Build(QueryExecutor);

    private ICatalogProvider? _catalog;

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new CassandraBrowseProvider();

    /// <inheritdoc />
    public IDataEditProvider DataEditor => _unsupported;

    /// <inheritdoc />
    public IDocumentEditProvider DocumentEditor => Editor;

    /// <inheritdoc />
    public IContainerAdminProvider ContainerAdmin => Admin;

    /// <inheritdoc />
    public IAccessControlProvider AccessControl => Access;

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
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Keyspaces, tables, materialized views, columns (partition and clustering keys marked) and secondary indexes."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported, "The create script is not rebuilt from the driver metadata."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Paged by skipping rows; equals and comparison filters use ALLOW FILTERING; no sort; collections appear as JSON."),
                new(CapabilityKeys.DocumentEdit, CapabilityState.Partial, "One row at a time as JSON, confirmed, always with a lightweight transaction; counter tables are not edited."),
                new(CapabilityKeys.ContainerAdmin, CapabilityState.Partial, "Keyspaces and tables: create, alter, drop and truncate, from a JSON definition."),
                new(CapabilityKeys.IndexAdmin, CapabilityState.Partial, "Secondary indexes on one column."),
                .. ReadOnlyCapabilities.Unsupported(ReadOnlyNote).Where(c =>
                    c.Key is not (CapabilityKeys.DocumentEdit or CapabilityKeys.ContainerAdmin or CapabilityKeys.IndexAdmin)),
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
