using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Connections;
using MyDataAdministrator.Application.Metadata;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.Application.Sessions;

namespace MyDataAdministrator.Application;

/// <summary>Registers the application layer (DADS §13.2).</summary>
public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Adds the use cases. Ports (repositories, secret store, connector registry, session manager,
    /// statement classifier) are registered by their own modules.
    /// </summary>
    public static IServiceCollection AddMdaApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(new QueryExecutionLimits());

        services.AddScoped<ICreateConnectionUseCase, CreateConnectionUseCase>();
        services.AddScoped<IListConnectionsUseCase, ListConnectionsUseCase>();
        services.AddScoped<ITestConnectionUseCase, TestConnectionUseCase>();
        services.AddScoped<IOpenSessionUseCase, OpenSessionUseCase>();
        services.AddScoped<ICloseSessionUseCase, CloseSessionUseCase>();
        services.AddScoped<IExecuteQueryUseCase, ExecuteQueryUseCase>();
        services.AddScoped<IListMetadataUseCase, ListMetadataUseCase>();
        return services;
    }
}
