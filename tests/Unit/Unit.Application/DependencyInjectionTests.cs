using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyDataAdministrator.Application;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Engines.ImportExport;
using MyDataAdministrator.Engines.Security;
using MyDataAdministrator.Engines.Sql;
using MyDataAdministrator.Security;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

public sealed class DependencyInjectionTests
{
    [Fact]
    public void AddMdaApplication_ResolvesEveryUseCaseWithValidatedScopes()
    {
        var services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton<IConnectorRegistry>(new FakeConnectorRegistry(new FakeConnector()))
            .AddSingleton<ISessionManager, FakeSessionManager>()
            .AddSingleton<IStatementClassifier, FixedStatementClassifier>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Schema.ISchemaPlanner, FakePlanner>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IMigrationHistoryRepository, InMemoryMigrationHistory>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IMetricSampleRepository, MemorySamples>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IAlertRepository, MemoryAlerts>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IBackupRunRepository, MemoryBackupRuns>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IScheduleRepository, MemorySchedule>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IAiProviderRepository, MemoryAiProviders>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IAiConsentRepository, MemoryAiConsents>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Ai.IAiProviderRegistry>(new FakeAiRegistry(new FakeAiProvider()))
            .AddSingleton<ISecretStore, InMemorySecretStore>()
            .AddSingleton<ICredentialSource, StoreCredentialSource>()
            .AddScoped<IConnectionProfileRepository, InMemoryConnectionProfileRepository>()
            .AddScoped<IQueryHistoryRepository, InMemoryQueryHistoryRepository>()
            .AddScoped<IEditorDraftRepository, InMemoryEditorDraftRepository>()
            .AddScoped<IAuditRepository, InMemoryAuditRepository>()
            .AddScoped<IPreferenceRepository, InMemoryPreferenceRepository>()
            .AddMdaSql()
            .AddMdaSecurity()
            .AddMdaImportExport()
            .AddMdaApplication();

        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IListConnectionsUseCase>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ITestConnectionUseCase>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IOpenSessionUseCase>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICloseSessionUseCase>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IExecuteQueryUseCase>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IListMetadataUseCase>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IQueryHistoryUseCases>());
    }

    [Fact]
    public void AddMdaApplication_KeepsTimeProviderAlreadyRegistered()
    {
        var custom = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var services = new ServiceCollection().AddSingleton<TimeProvider>(custom).AddMdaApplication();

        using var provider = services.BuildServiceProvider();

        Assert.Same(custom, provider.GetRequiredService<TimeProvider>());
    }
}
