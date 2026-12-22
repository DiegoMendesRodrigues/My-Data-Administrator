using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.Schema;

namespace MyDataAdministrator.Engines.Modeling;

/// <summary>Registers the Modeling Engine.</summary>
public static class ModelingServiceCollectionExtensions
{
    /// <summary>Registers the model file serializer.</summary>
    public static IServiceCollection AddMdaModeling(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<ISchemaModelSerializer, SchemaModelSerializer>();
        services.TryAddSingleton<IErDiagramService, ErDiagramService>();
        services.TryAddSingleton<IDataDictionaryService, DataDictionaryService>();
        return services;
    }
}
