using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.Generation;

namespace MyDataAdministrator.Engines.DataGeneration;

/// <summary>Registers the generator of fictitious data (RF-MDA-036, ADR-MDA-077).</summary>
public static class DataGenerationServiceCollectionExtensions
{
    /// <summary>Adds the catalog, the planner and the row generators.</summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddMdaDataGeneration(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IValueGeneratorCatalog, ValueGeneratorCatalog>();
        services.TryAddSingleton<IGenerationPlanner, GenerationPlanner>();
        services.TryAddSingleton<IRowGeneratorFactory, RowGeneratorFactory>();
        return services;
    }
}
