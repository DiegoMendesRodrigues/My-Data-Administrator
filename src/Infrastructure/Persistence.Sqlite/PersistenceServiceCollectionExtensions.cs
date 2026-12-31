using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite;

/// <summary>Registers local SQLite persistence.</summary>
public static class PersistenceServiceCollectionExtensions
{
    /// <summary>Adds the database context, repositories and the startup initializer.</summary>
    public static IServiceCollection AddMdaPersistence(this IServiceCollection services, LocalStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(options);
        services.TryAddSingleton<LocalDatabaseKey>();
        services.AddDbContext<MdaDbContext>((provider, o) => o.UseSqlite(provider.GetRequiredService<LocalDatabaseKey>().ConnectionString(options)));
        services.AddScoped<IConnectionProfileRepository, ConnectionProfileRepository>();
        services.AddScoped<IQueryHistoryRepository, QueryHistoryRepository>();
        services.AddScoped<IEditorDraftRepository, EditorDraftRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IMigrationHistoryRepository, MigrationHistoryRepository>();
        services.AddScoped<IProjectRepository, ProjectRepository>();
        services.AddScoped<IGitHostAccountRepository, GitHostAccountRepository>();
        services.AddScoped<IFavoriteRepository, FavoriteRepository>();
        services.AddScoped<IScriptBookmarkRepository, ScriptBookmarkRepository>();
        services.AddScoped<ITransferUnitRepository, TransferUnitRepository>();
        services.AddScoped<IMetricSampleRepository, MetricSampleRepository>();
        services.AddScoped<IAlertRepository, AlertRepository>();
        services.AddScoped<IBackupRunRepository, BackupRunRepository>();
        services.AddScoped<IPreferenceRepository, PreferenceRepository>();
        services.AddScoped<ISshKnownHostRepository, SshKnownHostRepository>();
        services.AddScoped<ISqlSnippetRepository, SqlSnippetRepository>();
        services.AddScoped<ISavedTaskRepository, SavedTaskRepository>();
        services.AddScoped<IAiProviderRepository, AiProviderRepository>();
        services.AddScoped<IAiConsentRepository, AiConsentRepository>();
        services.AddScoped<LocalDatabaseInitializer>();
        return services;
    }
}
