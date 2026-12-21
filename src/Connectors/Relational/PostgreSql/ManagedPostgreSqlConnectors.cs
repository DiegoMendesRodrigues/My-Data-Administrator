using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>Amazon Aurora PostgreSQL-Compatible (ADR-MDA-030): the PostgreSQL protocol; user and password.</summary>
public sealed class AuroraPostgreSqlConnector(TimeProvider timeProvider) : PostgreSqlConnector(Id, "Amazon Aurora PostgreSQL", timeProvider)
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public new const string Id = "aurora-postgresql";
}

/// <summary>Google AlloyDB for PostgreSQL (ADR-MDA-030): the PostgreSQL protocol; user and password.</summary>
public sealed class AlloyDbConnector(TimeProvider timeProvider) : PostgreSqlConnector(Id, "Google AlloyDB for PostgreSQL", timeProvider)
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public new const string Id = "alloydb";
}

/// <summary>Google Cloud SQL for PostgreSQL (ADR-MDA-030): the PostgreSQL protocol; user and password.</summary>
public sealed class CloudSqlPostgreSqlConnector(TimeProvider timeProvider) : PostgreSqlConnector(Id, "Google Cloud SQL for PostgreSQL", timeProvider)
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public new const string Id = "cloudsql-postgresql";
}

/// <summary>Registration of the managed PostgreSQL services.</summary>
public static class ManagedPostgreSqlServiceCollectionExtensions
{
    /// <summary>Registers the Aurora PostgreSQL, AlloyDB and Cloud SQL PostgreSQL connectors (stateless singletons).</summary>
    public static IServiceCollection AddMdaManagedPostgreSqlConnectors(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IDatabaseConnector, AuroraPostgreSqlConnector>();
        services.AddSingleton<IDatabaseConnector, AlloyDbConnector>();
        return services.AddSingleton<IDatabaseConnector, CloudSqlPostgreSqlConnector>();
    }
}
