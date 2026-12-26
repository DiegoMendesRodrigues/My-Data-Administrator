using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.Aggregation;

namespace MyDataAdministrator.Engines.Data;

/// <summary>Registers the calculation engine (RF-MDA-037, ADR-MDA-075).</summary>
public static class DataServiceCollectionExtensions
{
    /// <summary>Adds <see cref="IRowAggregatorFactory"/>.</summary>
    /// <param name="services">Service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddMdaData(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IRowAggregatorFactory, RowAggregatorFactory>();
        return services;
    }
}
