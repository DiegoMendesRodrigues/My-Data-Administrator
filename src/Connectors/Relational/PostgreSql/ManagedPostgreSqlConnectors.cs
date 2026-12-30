using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>Amazon Aurora PostgreSQL-Compatible (ADR-MDA-030): the PostgreSQL protocol; user and password.</summary>
public sealed class AuroraPostgreSqlConnector(TimeProvider timeProvider) : PostgreSqlConnector(Id, "Amazon Aurora PostgreSQL", timeProvider, [nameof(AuthenticationKind.UsernamePassword), nameof(AuthenticationKind.ExternalIdentity)], ["region", "aws_profile"])
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public new const string Id = "aurora-postgresql";
}

/// <summary>Google AlloyDB for PostgreSQL (ADR-MDA-030): the PostgreSQL protocol; user and password.</summary>
public sealed class AlloyDbConnector(TimeProvider timeProvider) : PostgreSqlConnector(Id, "Google AlloyDB for PostgreSQL", timeProvider, [nameof(AuthenticationKind.UsernamePassword), nameof(AuthenticationKind.ExternalIdentity)])
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public new const string Id = "alloydb";
}

/// <summary>Google Cloud SQL for PostgreSQL (ADR-MDA-030): the PostgreSQL protocol; user and password.</summary>
public sealed class CloudSqlPostgreSqlConnector(TimeProvider timeProvider) : PostgreSqlConnector(Id, "Google Cloud SQL for PostgreSQL", timeProvider, [nameof(AuthenticationKind.UsernamePassword), nameof(AuthenticationKind.ExternalIdentity)])
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public new const string Id = "cloudsql-postgresql";
}

/// <summary>
/// Amazon Aurora DSQL (ADR-MDA-031): the PostgreSQL protocol, IAM tokens only. No foreign keys, one DDL statement per transaction,
/// at most 3,000 rows changed per transaction and optimistic concurrency, so the schema sync is not offered.
/// </summary>
public sealed class AuroraDsqlConnector(TimeProvider timeProvider)
    : PostgreSqlConnector(Id, "Amazon Aurora DSQL", timeProvider, [nameof(AuthenticationKind.ExternalIdentity)], ["region", "aws_profile"])
{
    /// <summary>The service has no materialized views.</summary>
    public override IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [SchemaFolder.Tables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.Functions, SchemaFolder.Procedures, SchemaFolder.Sequences];

    /// <inheritdoc />
    public override IMonitoringProvider? Monitoring => null;

    /// <inheritdoc />
    public override IPlanProvider? Plans => null;

    /// <summary>Access is managed by IAM in the service.</summary>
    public override IAccessControlProvider? AccessControl => null;

    /// <summary>The service lacks most of the catalog (no extensions, tablespaces or publications).</summary>
    public override ICatalogProvider? Catalog => null;

    /// <summary>The service does not support <c>pg_dump</c>.</summary>
    public override IToolBackupProvider? ToolBackup => null;

    /// <summary>The service has no <c>VACUUM</c>.</summary>
    public override IAdminActionProvider AdminActions { get; } =
        new RelationalAdminBuilder(BrowseDialect.PostgreSql, AdminFlavor.PostgreSql) { Vacuum = false };

    private const string Limits = "Aurora DSQL has no foreign keys, one DDL statement per transaction and at most 3,000 rows changed per transaction.";

    /// <summary>Connector ID stored in connection profiles.</summary>
    public new const string Id = "aurora-dsql";

    private protected override CapabilityDescriptor[] Adjust(CapabilityDescriptor[] capabilities) =>
        CapabilityAdjustments.Replace(
            capabilities,
            new CapabilityDescriptor(CapabilityKeys.AccessRead, CapabilityState.Unsupported, "Access is managed by IAM in Aurora DSQL."),
            new CapabilityDescriptor(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Unsupported, "Access is managed by IAM in Aurora DSQL."),
            new CapabilityDescriptor(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Unsupported, "Access is managed by IAM in Aurora DSQL."),
            new CapabilityDescriptor(CapabilityKeys.Transactions, CapabilityState.Partial, "Optimistic concurrency: a conflicting transaction fails and must be retried. " + Limits),
            new CapabilityDescriptor(CapabilityKeys.SchemaSync, CapabilityState.Unsupported, Limits),
            new CapabilityDescriptor(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Unsupported, Limits),
            new CapabilityDescriptor(CapabilityKeys.DataTransfer, CapabilityState.Partial, Limits),
            new CapabilityDescriptor(CapabilityKeys.DataImport, CapabilityState.Partial, Limits),
            new CapabilityDescriptor(CapabilityKeys.DataEdit, CapabilityState.Partial, "A conflicting transaction fails when saved and nothing is kept. " + Limits),
            new CapabilityDescriptor(CapabilityKeys.SchemaRead, CapabilityState.Partial, "No foreign keys exist to read. Not verified against the service (paid, outside the CI)."));
}

/// <summary>Registration of the managed PostgreSQL services.</summary>
public static class ManagedPostgreSqlServiceCollectionExtensions
{
    /// <summary>Registers the Aurora PostgreSQL, Aurora DSQL, AlloyDB and Cloud SQL PostgreSQL connectors (stateless singletons).</summary>
    public static IServiceCollection AddMdaManagedPostgreSqlConnectors(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IDatabaseConnector, AuroraPostgreSqlConnector>();
        services.AddSingleton<IDatabaseConnector, AlloyDbConnector>();
        services.AddSingleton<IDatabaseConnector, AuroraDsqlConnector>();
        return services.AddSingleton<IDatabaseConnector, CloudSqlPostgreSqlConnector>();
    }
}
