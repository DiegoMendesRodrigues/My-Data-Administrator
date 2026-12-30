using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Common;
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

    private const string ReadOnlyNote = "Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).";

    private static readonly CouchDbAccessEditor Access = new();

    private static readonly CouchDbDocumentEditor Editor = new();

    private static readonly CouchDbContainerAdmin Admin = new();

    private readonly CouchDbQueryExecutor _executor = new();
    private readonly UnsupportedWriteProviders _unsupported = new("CouchDB", CouchDbErrors.Unsupported);

    /// <summary>Creates the connector.</summary>
    public CouchDbConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(Id, "CouchDB", "Document", Version, ["windows", "linux"], [nameof(AuthenticationKind.None), nameof(AuthenticationKind.UsernamePassword)], Tls: TlsSupport.OnOff)
        {
            Network = new NetworkSupport(NetworkModes.Socks5, VerifyFullThroughTunnel: true),
        };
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
    public ICatalogProvider? Catalog { get; } = CouchDbCatalog.Build();

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new CouchDbBrowseProvider();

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
                new(CapabilityKeys.QueryExecute, CapabilityState.ReadOnly, "Only find and countDocuments, written as a JSON command (Mango); no SQL."),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Databases are listed as collections of documents; fields are inferred from a sample of 100 documents. Without an administrator, name the database in the profile."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported, "Databases have no create script."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Paged by offset in _id order; sorting needs a Mango index on the field; nested values appear as JSON."),
                new(CapabilityKeys.DocumentEdit, CapabilityState.Partial, "One document at a time, confirmed, refused when its _rev changed; attachments are not edited."),
                new(CapabilityKeys.ContainerAdmin, CapabilityState.Partial, "Databases and design documents; _security is not edited."),
                new(CapabilityKeys.IndexAdmin, CapabilityState.Partial, "Mango JSON indexes are created and removed."),
                .. ReadOnlyCapabilities.Unsupported(ReadOnlyNote).Where(c =>
                    c.Key is not (CapabilityKeys.DocumentEdit or CapabilityKeys.ContainerAdmin or CapabilityKeys.IndexAdmin)),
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
