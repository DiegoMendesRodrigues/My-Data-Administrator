using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Connections;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Application.History;
using MyDataAdministrator.Application.Metadata;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.Application.Sessions;
using MyDataAdministrator.Application.Transactions;

namespace MyDataAdministrator.Application;

/// <summary>Registers the application layer (DADS §13.2).</summary>
public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Adds the use cases. The SQL ports (classifier, splitter, dialects, credential detector) come from <c>AddMdaSql()</c> in the SQL engine; the other ports
    /// (repositories, secret store, connector registry, session manager) are registered by their
    /// own modules.
    /// </summary>
    public static IServiceCollection AddMdaApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(new QueryExecutionLimits());

        services.TryAddSingleton<QueryHistoryInsertCounter>();
        services.AddScoped<QueryHistorySettingsStore>();
        services.AddScoped<QueryHistoryRecorder>();
        services.TryAddSingleton<AuditInsertCounter>();
        services.AddScoped<AuditSettingsStore>();
        services.AddScoped<AuditRecorder>();
        services.AddScoped<ISqlSnippetUseCases, Snippets.SqlSnippetUseCases>();
        services.AddScoped<ICatalogUseCases, Catalog.CatalogUseCases>();
        services.AddScoped<ISavedTaskUseCases, Catalog.SavedTaskUseCases>();
        services.AddScoped<IAuditUseCases, AuditUseCases>();
        services.TryAddSingleton<Debugging.DebugSessionRegistry>();
        services.AddScoped<IRoutineDebugUseCases, Debugging.RoutineDebugUseCases>();
        services.AddScoped<Ai.AiSettingsStore>();
        services.AddScoped<IAiProviderUseCases, Ai.AiProviderUseCases>();
        services.AddScoped<IAiAssistantUseCases, Ai.AiAssistantUseCases>();
        services.AddSingleton<Ai.AiPendingSends>();
        services.AddSingleton<Ai.AiRateLimiter>();
        services.AddScoped<IMonitoringUseCases, Monitoring.MonitoringUseCases>();
        services.AddScoped<IMetricsUseCases, Monitoring.MetricsUseCases>();
        services.AddScoped<IAccessControlUseCases, Access.AccessControlUseCases>();
        services.AddScoped<IAlertUseCases, Monitoring.AlertUseCases>();
        services.AddScoped<IBackupUseCases, Monitoring.BackupUseCases>();
        services.AddSingleton<AlertSignal>();
        services.AddScoped<IQueryAnalysisUseCases, Monitoring.QueryAnalysisUseCases>();
        services.AddSingleton<IMetricsCollectionLoop, Monitoring.MetricsCollectionLoop>();
        services.AddScoped<IAppearanceUseCases, Appearance.AppearanceUseCases>();
        services.AddScoped<IUpdateCheckUseCases, Updates.UpdateCheckUseCases>();
        services.AddScoped<IShortcutUseCases, Appearance.ShortcutUseCases>();
        services.AddScoped<IQueryHistoryUseCases, QueryHistoryUseCases>();
        services.AddScoped<IEditorDraftUseCases, Editor.EditorDraftUseCases>();
        services.AddScoped<IProjectUseCases, Projects.ProjectUseCases>();
        services.AddScoped<IProjectFileUseCases, Projects.ProjectFileUseCases>();
        services.AddScoped<IFavoriteUseCases, Projects.FavoriteUseCases>();
        services.AddScoped<IBookmarkUseCases, Projects.BookmarkUseCases>();
        services.AddScoped<IGitRepositoryUseCases, Git.GitRepositoryUseCases>();
        services.AddScoped<IGitCommitUseCase, Git.GitCommitUseCase>();
        services.AddScoped<IGitSyncUseCase, Git.GitSyncUseCase>();
        services.AddScoped<IGitBranchUseCases, Git.GitBranchUseCases>();
        services.AddScoped<IGitConflictUseCases, Git.GitConflictUseCases>();
        services.AddScoped<ICloneRepositoryUseCase, Git.CloneRepositoryUseCase>();
        services.AddScoped<IGitHostAccountUseCases, GitHosting.GitHostAccountUseCases>();
        services.AddScoped<IHostedRepositoryUseCases, GitHosting.HostedRepositoryUseCases>();

        services.AddScoped<ICreateConnectionUseCase, CreateConnectionUseCase>();
        services.AddScoped<IListConnectionsUseCase, ListConnectionsUseCase>();
        services.AddScoped<IListConnectorsUseCase, ListConnectorsUseCase>();
        services.AddScoped<ITestConnectionUseCase, TestConnectionUseCase>();
        services.AddScoped<ITestConnectionSettingsUseCase, TestConnectionSettingsUseCase>();
        services.AddScoped<IOpenSessionUseCase, OpenSessionUseCase>();
        services.AddScoped<ICloseSessionUseCase, CloseSessionUseCase>();
        services.AddScoped<ICreateLocalDatabaseUseCase, CreateLocalDatabaseUseCase>();
        services.AddScoped<TransactionAudit>();
        services.AddScoped<ISessionTransactionUseCases, SessionTransactionUseCases>();
        services.AddScoped<IExecuteQueryUseCase, ExecuteQueryUseCase>();
        services.AddScoped<IListMetadataUseCase, ListMetadataUseCase>();
        services.AddScoped<IBrowseTableDataUseCase, DataBrowsing.BrowseTableDataUseCase>();
        services.AddScoped<IReadCellValueUseCase, DataBrowsing.ReadCellValueUseCase>();
        services.AddScoped<IReprojectShapesUseCase, Spatial.ReprojectShapesUseCase>();
        services.AddScoped<IReadSchemaUseCase, Schema.ReadSchemaUseCase>();
        services.AddScoped<IGenerateSchemaScriptUseCase, Schema.GenerateSchemaScriptUseCase>();
        services.AddScoped<ICompareSchemaUseCase, Schema.CompareSchemaUseCase>();
        services.AddScoped<IListTablesUseCase, DataTransfer.ListTablesUseCase>();
        services.AddScoped<ITransferTableUseCase, DataTransfer.TransferTableUseCase>();
        services.AddScoped<ICopyDatabaseUseCase, DataTransfer.CopyDatabaseUseCase>();
        services.AddScoped<IBatchTransferUseCase, DataTransfer.BatchTransferUseCase>();
        services.AddScoped<ITransferLeftoverUseCases, DataTransfer.TransferLeftoverUseCases>();
        services.AddScoped<IOperationReportUseCase, DataTransfer.OperationReportUseCase>();
        services.AddScoped<ICompareTableDataUseCase, DataComparison.CompareTableDataUseCase>();
        services.AddScoped<ISyncTableDataUseCase, DataComparison.SyncTableDataUseCase>();
        services.AddScoped<DataGeneration.GenerationAnalysis>();
        services.AddScoped<IPreviewGeneratedDataUseCase, DataGeneration.PreviewGeneratedDataUseCase>();
        services.AddScoped<IGenerateDataUseCase, DataGeneration.GenerateDataUseCase>();
        services.AddScoped<IPreviewSyncUseCase, Schema.PreviewSyncUseCase>();
        services.AddScoped<IExecuteSyncUseCase, Schema.ExecuteSyncUseCase>();
        services.AddScoped<ITableDesignUseCases, Schema.TableDesignUseCases>();
        services.AddScoped<Schema.MigrationRecorder>();
        services.AddScoped<IMigrationHistoryUseCases, Schema.MigrationHistoryUseCases>();
        services.AddScoped<IExportDataUseCase, DataExport.ExportDataUseCase>();
        services.AddScoped<IPreviewImportUseCase, DataImport.PreviewImportUseCase>();
        services.AddScoped<IImportDataUseCase, DataImport.ImportDataUseCase>();
        services.AddScoped<IExportImportReportUseCase, DataImport.ExportImportReportUseCase>();
        services.AddScoped<IPreviewAdminActionUseCase, Admin.PreviewAdminActionUseCase>();
        services.AddScoped<IExecuteAdminActionUseCase, Admin.ExecuteAdminActionUseCase>();
        services.AddScoped<IReadSequenceUseCase, Admin.ReadSequenceUseCase>();
        services.AddScoped<IApplyDataChangesUseCase, DataEditing.ApplyDataChangesUseCase>();
        services.AddScoped<IOpenDocumentUseCase, ItemEditing.OpenDocumentUseCase>();
        services.AddScoped<IPreviewDocumentChangeUseCase, ItemEditing.PreviewDocumentChangeUseCase>();
        services.AddScoped<IApplyDocumentChangeUseCase, ItemEditing.ApplyDocumentChangeUseCase>();
        services.AddScoped<IItemWriteSupportUseCase, ItemEditing.ItemWriteSupportUseCase>();
        services.AddScoped<IReadContainerDefinitionUseCase, ItemEditing.ReadContainerDefinitionUseCase>();
        services.AddScoped<IPreviewContainerActionUseCase, ItemEditing.PreviewContainerActionUseCase>();
        services.AddScoped<IApplyContainerActionUseCase, ItemEditing.ApplyContainerActionUseCase>();
        services.AddScoped<IOpenKeyUseCase, ItemEditing.OpenKeyUseCase>();
        services.AddScoped<IPreviewKeyChangeUseCase, ItemEditing.PreviewKeyChangeUseCase>();
        services.AddScoped<IApplyKeyChangeUseCase, ItemEditing.ApplyKeyChangeUseCase>();
        services.AddScoped<IGetCreateScriptUseCase, GetCreateScriptUseCase>();
        services.AddScoped<ISearchObjectsUseCase, Search.SearchObjectsUseCase>();
        services.AddScoped<ISearchDataUseCase, Search.SearchDataUseCase>();
        services.AddScoped<IAggregateDataUseCase, Aggregation.AggregateDataUseCase>();
        services.AddScoped<IUpdateConnectionUseCase, UpdateConnectionUseCase>();
        services.AddScoped<IUpdateConnectionPasswordUseCase, UpdateConnectionPasswordUseCase>();
        services.AddScoped<ISetConnectionGroupUseCase, SetConnectionGroupUseCase>();
        services.AddScoped<IRenameConnectionUseCase, RenameConnectionUseCase>();
        services.AddScoped<IDuplicateConnectionUseCase, DuplicateConnectionUseCase>();
        services.AddScoped<IDeleteConnectionUseCase, DeleteConnectionUseCase>();
        services.AddScoped<ISshHostKeyUseCases, SshHostKeyUseCases>();
        return services;
    }
}
