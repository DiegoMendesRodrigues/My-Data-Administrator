using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Connections;
using MyDataAdministrator.Application.History;
using MyDataAdministrator.Application.Metadata;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.Application.Sessions;
using MyDataAdministrator.Application.Sql;

namespace MyDataAdministrator.Application;

/// <summary>Registers the application layer (DADS §13.2).</summary>
public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Adds the use cases and the default conservative statement classifier. The other ports
    /// (repositories, secret store, connector registry, session manager) are registered by their
    /// own modules.
    /// </summary>
    public static IServiceCollection AddMdaApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(new QueryExecutionLimits());
        services.TryAddSingleton<IStatementClassifier, ConservativeStatementClassifier>();

        services.TryAddSingleton<QueryHistoryInsertCounter>();
        services.AddScoped<QueryHistorySettingsStore>();
        services.AddScoped<QueryHistoryRecorder>();
        services.AddScoped<IQueryHistoryUseCases, QueryHistoryUseCases>();

        services.AddScoped<ICreateConnectionUseCase, CreateConnectionUseCase>();
        services.AddScoped<IListConnectionsUseCase, ListConnectionsUseCase>();
        services.AddScoped<IListConnectorsUseCase, ListConnectorsUseCase>();
        services.AddScoped<ITestConnectionUseCase, TestConnectionUseCase>();
        services.AddScoped<IOpenSessionUseCase, OpenSessionUseCase>();
        services.AddScoped<ICloseSessionUseCase, CloseSessionUseCase>();
        services.AddScoped<IExecuteQueryUseCase, ExecuteQueryUseCase>();
        services.AddScoped<IListMetadataUseCase, ListMetadataUseCase>();
        services.AddScoped<IGetCreateScriptUseCase, GetCreateScriptUseCase>();
        services.AddScoped<IUpdateConnectionUseCase, UpdateConnectionUseCase>();
        services.AddScoped<IDuplicateConnectionUseCase, DuplicateConnectionUseCase>();
        services.AddScoped<IDeleteConnectionUseCase, DeleteConnectionUseCase>();
        return services;
    }
}
