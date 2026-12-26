using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.Schema;

namespace MyDataAdministrator.Engines.Migration;

/// <summary>Registers the schema comparison engine (RF-MDA-042, ADR-MDA-026).</summary>
public static class MigrationServiceCollectionExtensions
{
    /// <summary>Adds <see cref="ISchemaPlanner"/>.</summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddMdaMigration(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<ISchemaPlanner, SchemaPlanner>();
        services.TryAddSingleton<IBatchTransferPlanner, BatchTransferPlanner>();
        services.TryAddSingleton<IRowComparer, RowComparer>();
        return services;
    }
}
