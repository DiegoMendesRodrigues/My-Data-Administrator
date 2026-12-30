using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.MySql;

/// <summary>Amazon Aurora MySQL-Compatible (ADR-MDA-030): the MySQL protocol and dialect; user and password.</summary>
public sealed class AuroraMySqlConnector(TimeProvider timeProvider) : MySqlFamilyConnector(Id, "Amazon Aurora MySQL", timeProvider, MySqlServerConnector.Id, [nameof(AuthenticationKind.UsernamePassword), nameof(AuthenticationKind.ExternalIdentity)], ["region", "aws_profile"])
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "aurora-mysql";
}

/// <summary>Google Cloud SQL for MySQL (ADR-MDA-030): the MySQL protocol and dialect; user and password.</summary>
public sealed class CloudSqlMySqlConnector(TimeProvider timeProvider) : MySqlFamilyConnector(Id, "Google Cloud SQL for MySQL", timeProvider, MySqlServerConnector.Id, [nameof(AuthenticationKind.UsernamePassword), nameof(AuthenticationKind.ExternalIdentity)])
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "cloudsql-mysql";
}

/// <summary>
/// SingleStore (ADR-MDA-030): the MySQL protocol with its own engine. Foreign keys are accepted but not enforced, and the
/// behaviour is not verified against a server in the CI (the service is paid), so the capabilities say so.
/// </summary>
public sealed class SingleStoreConnector(TimeProvider timeProvider) : MySqlFamilyConnector(Id, "SingleStore", timeProvider)
{
    /// <inheritdoc />
    public override IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [SchemaFolder.Tables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.Functions, SchemaFolder.Procedures];

    /// <inheritdoc />
    public override IMonitoringProvider? Monitoring => null;

    /// <inheritdoc />
    public override IPlanProvider? Plans => null;

    /// <summary>The service has its own model of users and roles.</summary>
    public override IAccessControlProvider? AccessControl => null;

    /// <summary>Its catalog differs from MySQL's and is not read.</summary>
    public override ICatalogProvider? Catalog => null;

    private const string NotVerified = "Not verified against a SingleStore server (paid service, outside the CI).";

    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "singlestore";

    private protected override CapabilityDescriptor[] Adjust(CapabilityDescriptor[] capabilities) =>
        CapabilityAdjustments.Replace(
            capabilities,
            new(CapabilityKeys.Transactions, CapabilityState.Partial, "Only READ COMMITTED transactions. " + NotVerified),
            new(CapabilityKeys.SchemaRead, CapabilityState.Partial, "Foreign keys are read as declared but SingleStore does not enforce them. " + NotVerified),
            new(CapabilityKeys.SchemaSync, CapabilityState.Partial, "Foreign keys are not enforced by the server, so a synchronized key only documents the model. " + NotVerified),
            new(CapabilityKeys.DataTransfer, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.DataEdit, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.DataImport, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.AdminTableCreate, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.AdminTableRename, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.AdminTableTruncate, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.AdminTableDrop, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.AdminSchemaCreate, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.AdminSchemaDrop, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.AdminObjectDrop, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.AdminSequenceWrite, CapabilityState.Unsupported, "MySQL has no sequences."),
            new(CapabilityKeys.AdminIndexCreate, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.AdminIndexDrop, CapabilityState.Partial, NotVerified),
            new(CapabilityKeys.AccessRead, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
            new(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
            new(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."));
}

/// <summary>Registration of the managed MySQL services.</summary>
public static class ManagedMySqlServiceCollectionExtensions
{
    /// <summary>Registers the Aurora MySQL, Cloud SQL for MySQL and SingleStore connectors (stateless singletons).</summary>
    public static IServiceCollection AddMdaManagedMySqlConnectors(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IDatabaseConnector, AuroraMySqlConnector>();
        services.AddSingleton<IDatabaseConnector, CloudSqlMySqlConnector>();
        return services.AddSingleton<IDatabaseConnector, SingleStoreConnector>();
    }
}
