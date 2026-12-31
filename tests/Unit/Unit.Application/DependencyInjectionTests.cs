using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyDataAdministrator.Application;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Queries;
using MyDataAdministrator.Engines.Data;
using MyDataAdministrator.Engines.DataGeneration;
using MyDataAdministrator.Engines.ImportExport;
using MyDataAdministrator.Engines.Migration;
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
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Updates.IReleaseFeed, NoReleases>()
            .AddSingleton<IStatementClassifier, FixedStatementClassifier>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Schema.IBatchTransferPlanner, NoPlanner>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Schema.ISchemaPlanner, FakePlanner>()
            .AddMdaDataGeneration()
            .AddMdaMigration()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IMigrationHistoryRepository, InMemoryMigrationHistory>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.ITransferUnitRepository, NoTransferUnits>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IMetricSampleRepository, MemorySamples>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IAlertRepository, MemoryAlerts>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IBackupRunRepository, MemoryBackupRuns>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IAiProviderRepository, MemoryAiProviders>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IAiConsentRepository, MemoryAiConsents>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Ai.IAiProviderRegistry>(new FakeAiRegistry(new FakeAiProvider()))
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Ai.ILocalAiDetector, NoDetector>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Connectors.IExternalToolRunner, NoPrograms>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Connectors.IToolPackageInstaller, NoPackages>()
            .AddSingleton<ISecretStore, InMemorySecretStore>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Networking.IConnectionTransport, DirectTransport>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Networking.ITunnelFactory, NoTunnels>()
            .AddScoped<MyDataAdministrator.Application.Abstractions.Persistence.ISshKnownHostRepository, NoKnownHosts>()
            .AddSingleton<ICredentialSource, StoreCredentialSource>()
            .AddScoped<IConnectionProfileRepository, InMemoryConnectionProfileRepository>()
            .AddScoped<IQueryHistoryRepository, InMemoryQueryHistoryRepository>()
            .AddScoped<IEditorDraftRepository, InMemoryEditorDraftRepository>()
            .AddScoped<IAuditRepository, InMemoryAuditRepository>()
            .AddScoped<IPreferenceRepository, InMemoryPreferenceRepository>()
            .AddScoped<ISqlSnippetRepository, NoSnippets>()
            .AddScoped<ISavedTaskRepository, NoTasks>()
            .AddScoped<MyDataAdministrator.Application.Abstractions.Persistence.IProjectRepository, NoProjects>()
            .AddScoped<MyDataAdministrator.Application.Abstractions.Persistence.IFavoriteRepository, NoFavorites>()
            .AddScoped<MyDataAdministrator.Application.Abstractions.Persistence.IScriptBookmarkRepository, NoBookmarks>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Projects.IProjectFileStore, NoProjectFiles>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Git.IGitClient, NoGit>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.GitHosting.IGitHostingClient, NoGitHosting>()
            .AddSingleton<MyDataAdministrator.Application.Abstractions.Persistence.IGitHostAccountRepository, NoGitHostAccounts>()
            .AddMdaSql()
            .AddMdaSecurity()
            .AddMdaImportExport()
            .AddMdaData()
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

    private sealed class NoReleases : MyDataAdministrator.Application.Abstractions.Updates.IReleaseFeed
    {
        public Task<MyDataAdministrator.BuildingBlocks.Result<string>> GetLatestVersionAsync(CancellationToken cancellationToken) =>
            Task.FromResult(MyDataAdministrator.BuildingBlocks.Result<string>.Success("0.9.0"));
    }

    private sealed class NoTasks : ISavedTaskRepository
    {
        public Task<Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Tasks.SavedTaskDto>>> ListAsync(Guid connectionId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> SaveAsync(MyDataAdministrator.Application.Contracts.Tasks.SavedTaskDto task, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoSnippets : ISqlSnippetRepository
    {
        public Task<Result<IReadOnlyList<UserSnippet>>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> SaveAsync(UserSnippet snippet, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoPlanner : MyDataAdministrator.Application.Abstractions.Schema.IBatchTransferPlanner
    {
        public Task<MyDataAdministrator.Application.Contracts.Transfer.BatchPlan> PlanAsync(
            MyDataAdministrator.Application.Contracts.Transfer.BatchPlanInput input,
            Func<MyDataAdministrator.Application.Contracts.Transfer.SchemaProbe, CancellationToken, Task<long?>> probe,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoProjects : MyDataAdministrator.Application.Abstractions.Persistence.IProjectRepository
    {
        public Task<Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Projects.ProjectDto>>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> SaveAsync(MyDataAdministrator.Application.Contracts.Projects.ProjectDto project, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<IReadOnlyDictionary<string, MyDataAdministrator.Domain.Common.ConnectionId>>> GetLinksAsync(Guid projectId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> SetLinkAsync(Guid projectId, string alias, MyDataAdministrator.Domain.Common.ConnectionId? connectionId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<string?>> GetTrustedConfigurationAsync(Guid projectId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> SetTrustedConfigurationAsync(Guid projectId, string? hash, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoFavorites : MyDataAdministrator.Application.Abstractions.Persistence.IFavoriteRepository
    {
        public Task<Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Projects.FavoriteDto>>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> SaveAsync(MyDataAdministrator.Application.Contracts.Projects.FavoriteDto favorite, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoBookmarks : MyDataAdministrator.Application.Abstractions.Persistence.IScriptBookmarkRepository
    {
        public Task<Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Projects.BookmarkDto>>> ListAsync(Guid projectId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> ReplaceFileAsync(Guid projectId, string path, IReadOnlyList<MyDataAdministrator.Application.Contracts.Projects.BookmarkDto> bookmarks, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> MoveAsync(Guid projectId, string from, string? to, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    // Only the registration is checked here; nothing is called.
    private sealed class NoGitHosting : MyDataAdministrator.Application.Abstractions.GitHosting.IGitHostingClient
    {
        public Task<Result<string>> GetLoginAsync(ReadOnlyMemory<char> token, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<MyDataAdministrator.Application.Contracts.GitHosting.HostedRepositoryListDto>> ListAsync(ReadOnlyMemory<char> token, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<MyDataAdministrator.Application.Contracts.GitHosting.HostedRepositoryDto>> CreateAsync(
            ReadOnlyMemory<char> token, string? organization, string name, string description, bool isPrivate, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<MyDataAdministrator.Application.Contracts.GitHosting.HostedRepositoryDto>> UpdateAsync(
            ReadOnlyMemory<char> token, string fullName, MyDataAdministrator.Application.Contracts.GitHosting.HostedRepositoryPatch patch,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> DeleteAsync(ReadOnlyMemory<char> token, string fullName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class NoGitHostAccounts : MyDataAdministrator.Application.Abstractions.Persistence.IGitHostAccountRepository
    {
        public Task<Result<IReadOnlyList<MyDataAdministrator.Application.Abstractions.Persistence.StoredGitHostAccount>>> ListAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<Unit>> SaveAsync(MyDataAdministrator.Application.Abstractions.Persistence.StoredGitHostAccount account, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoGit : MyDataAdministrator.Application.Abstractions.Git.IGitClient
    {
        public Task<Result<GitInstallationDto>> DetectAsync(string? folder, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<GitRepositoryDto>> InspectAsync(GitLocation location, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> InitAsync(GitLocation location, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<GitStatusDto>> GetStatusAsync(GitLocation location, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<GitDiffDto>> GetDiffAsync(GitLocation location, GitDiffRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> StageAsync(GitLocation location, IReadOnlyList<string> paths, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> UnstageAsync(GitLocation location, IReadOnlyList<string> paths, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> DiscardAsync(GitLocation location, IReadOnlyList<string> paths, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> CommitAsync(GitLocation location, string message, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitCommitDto>>> LogAsync(GitLocation location, string? path, int skip, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitCommitFileDto>>> GetCommitFilesAsync(GitLocation location, string commit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<byte[]>> ReadFileAsync(GitLocation location, string commit, string path, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<GitOutgoingDto>> GetStagedAsync(GitLocation location, Action<GitAddedLine> added, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<GitOutgoingDto>> GetUnpushedAsync(GitLocation location, string remote, Action<GitAddedLine> added, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<string>> GetPushAddressAsync(GitLocation location, string remote, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<string>> ResolveCommitAsync(GitLocation location, string revision, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitBranchDto>>> GetBranchesAsync(GitLocation location, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> SwitchAsync(GitLocation location, string branch, bool create, string? follow, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> DeleteBranchAsync(GitLocation location, string branch, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> AddRemoteAsync(GitLocation location, string name, string url, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> ReplaceRemoteAsync(GitLocation location, string name, string url, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> FetchAsync(GitLocation location, string remote, Action<string>? progress, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> MergeAsync(GitLocation location, string branch, bool onlyForward, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> PushAsync(GitLocation location, string remote, string branch, Action<string>? progress, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> ResolveAsync(GitLocation location, string path, bool mine, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> ConcludeMergeAsync(GitLocation location, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> AbortMergeAsync(GitLocation location, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<GitCloneDto>> CloneAsync(string executable, string url, string folder, Action<string>? progress, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> FinishCloneAsync(string executable, GitCloneDto clone, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<Unit>> DiscardCloneAsync(GitCloneDto clone, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoProjectFiles : MyDataAdministrator.Application.Abstractions.Projects.IProjectFileStore
    {
        public Task<Result<Unit>> WriteFileAsync(string root, string relativePath, byte[] content, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Result<string> ValidateRoot(string folder) => throw new NotSupportedException();

        public Result<string> Resolve(string root, string relativePath) => throw new NotSupportedException();

        public Task<Result<MyDataAdministrator.Application.Contracts.Projects.ProjectTree>> ListAsync(string root, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<MyDataAdministrator.Application.Contracts.Projects.ProjectManifest>> ReadManifestAsync(string root, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> WriteManifestAsync(string root, MyDataAdministrator.Application.Contracts.Projects.ProjectManifest manifest, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> CreateScaffoldAsync(string root, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> CreateFileAsync(string root, string relativePath, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> CreateFolderAsync(string root, string relativePath, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> RenameAsync(string root, string from, string to, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<string>> DuplicateAsync(string root, string relativePath, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> DeleteAsync(string root, string relativePath, CancellationToken cancellationToken) => throw new NotSupportedException();

        public string DefaultFolder => string.Empty;
    }
}

internal sealed class NoPrograms : MyDataAdministrator.Application.Abstractions.Connectors.IExternalToolRunner
{
    public string? Find(IReadOnlyList<string> tools, string? folder) => null;

    public Task<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Abstractions.Connectors.ToolRunOutcome>> RunAsync(
        string executable, MyDataAdministrator.Application.Abstractions.Connectors.ToolInvocation invocation, ReadOnlyMemory<char> password,
        CancellationToken cancellationToken) => throw new NotSupportedException();
}

internal sealed class NoPackages : MyDataAdministrator.Application.Abstractions.Connectors.IToolPackageInstaller
{
    public MyDataAdministrator.Application.Contracts.Backup.ToolPackageInfo? ForTools(IReadOnlyList<string> tools) => null;

    public Task<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.BuildingBlocks.Unit>> InstallAsync(
        string packageId, IProgress<long>? progress, CancellationToken cancellationToken) =>
        Task.FromResult<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.BuildingBlocks.Unit>>(MyDataAdministrator.BuildingBlocks.Unit.Value);
}

internal sealed class NoDetector : MyDataAdministrator.Application.Abstractions.Ai.ILocalAiDetector
{
    public Task<bool> IsAvailableAsync(string kind, Uri endpoint, CancellationToken cancellationToken) => Task.FromResult(false);
}
