using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.Application.Contracts.Tasks;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Migration;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;

namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>What is kept about the work done: synchronizations, transfers in flight, backups, tasks, projects, favorites and bookmarks.</summary>
public sealed class WorkRecordsPersistenceTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly ConnectionProfile _profile = Profile("Sales");
    private readonly ConnectionProfile _other = Profile("Stock");
    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DateTimeOffset Now => _time.GetUtcNow();

    private static ConnectionProfile Profile(string name) => ConnectionProfile.Create(
        name, new ConnectorId("sqlite"), EnvironmentKind.Test, AuthenticationKind.None,
        "db.local", null, null, null, readOnly: false, requireTls: true, 15, new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)).Value;

    private T Get<T>()
        where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    public async ValueTask InitializeAsync()
    {
        _services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton<TimeProvider>(_time)
            .AddMdaPersistence(new LocalStorageOptions(Path.Combine(_directory, "mda.db")))
            .BuildServiceProvider();
        _scope = _services.CreateAsyncScope();
        Assert.True((await Get<LocalDatabaseInitializer>().InitializeAsync(Ct)).IsSuccess);
        Assert.True((await Get<IConnectionProfileRepository>().AddAsync(_profile, Ct)).IsSuccess);
        Assert.True((await Get<IConnectionProfileRepository>().AddAsync(_other, Ct)).IsSuccess);
    }

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        TestFolder.Delete(_directory);
    }

    private async Task DeleteConnectionAsync() => Assert.True((await Get<IConnectionProfileRepository>().DeleteAsync(_profile.Id, Ct)).IsSuccess);

    private MigrationRun Run(int minutesAgo, ConnectionId? connection = null, MigrationStatus status = MigrationStatus.Applied) =>
        new(Guid.NewGuid(), connection, Now.AddMinutes(-minutesAgo), status, 3, 1, true, "HASH", status == MigrationStatus.Applied ? null : "db.refused");

    [Fact]
    public async Task Synchronizations_KeepEveryField_NewestFirst_AndOutliveTheirConnection()
    {
        var runs = Get<IMigrationHistoryRepository>();
        var partial = Run(5, _profile.Id, MigrationStatus.PartiallyApplied);
        var newest = Run(1, _other.Id);
        await runs.AddAsync(partial, Ct);
        await runs.AddAsync(newest, Ct);

        Assert.Equal([newest, partial], (await runs.ListAsync(null, 10, Ct)).Value);
        Assert.Equal([newest], (await runs.ListAsync(null, 1, Ct)).Value);
        Assert.Equal([partial], (await runs.ListAsync(_profile.Id, 10, Ct)).Value);

        await DeleteConnectionAsync();

        Assert.Equal([newest, partial with { ConnectionId = null }], (await runs.ListAsync(null, 10, Ct)).Value);
    }

    [Fact]
    public async Task Synchronizations_ArePurgedByAge_AndByCount_AlsoAtTheSameInstant()
    {
        var runs = Get<IMigrationHistoryRepository>();
        foreach (var run in new[] { Run(100), Run(10), Run(10), Run(10), Run(1) })
        {
            await runs.AddAsync(run, Ct);
        }

        Assert.Equal(1, (await runs.PurgeAsync(Now.AddMinutes(-50), 10, Ct)).Value);
        Assert.Equal(2, (await runs.PurgeAsync(Now.AddMinutes(-50), 2, Ct)).Value);
        Assert.Equal([1, 10], (await runs.ListAsync(null, 10, Ct)).Value.Select(r => (int)(Now - r.StartedAtUtc).TotalMinutes));
        Assert.Equal(0, (await runs.PurgeAsync(Now.AddMinutes(-50), 2, Ct)).Value);
    }

    [Fact]
    public async Task ATransferInFlight_IsFoundAtTheNextStart_UntilItIsRemoved()
    {
        var units = Get<ITransferUnitRepository>();
        var unit = new TransferUnit(Guid.NewGuid(), _profile.Id, "shop", ["public.orders", "it's; a \"table\""], Now);
        Assert.True((await units.AddAsync(unit, Ct)).IsSuccess);

        await using (var next = _services.CreateAsyncScope())
        {
            var found = Assert.Single((await next.ServiceProvider.GetRequiredService<ITransferUnitRepository>().ListAsync(Ct)).Value);
            Assert.Equal(unit with { Tables = found.Tables }, found);
            Assert.Equal(unit.Tables, found.Tables);
        }

        await units.RemoveAsync(Guid.NewGuid(), Ct);
        Assert.Single((await units.ListAsync(Ct)).Value);
        await units.RemoveAsync(unit.Id, Ct);
        Assert.Empty((await units.ListAsync(Ct)).Value);
    }

    // The batch only creates tables after this record is saved: a refusal has to be a result, not an exception nor a success.
    [Fact]
    public async Task ATransferOfAnUnknownConnection_IsAStorageFailure_AndDoesNotSpoilTheNextSave()
    {
        var units = Get<ITransferUnitRepository>();

        var refused = await units.AddAsync(new TransferUnit(Guid.NewGuid(), ConnectionId.New(), null, ["t"], Now), Ct);
        var next = await units.AddAsync(new TransferUnit(Guid.NewGuid(), _profile.Id, null, ["t"], Now), Ct);

        Assert.Equal(("storage.write_failed", ErrorCategory.LocalStorage), (refused.Error!.Code, refused.Error.Category));
        Assert.True(next.IsSuccess);
        Assert.Single((await units.ListAsync(Ct)).Value);
    }

    [Fact]
    public async Task Backups_KeepWhetherTheyWereVerified_AndArePurged()
    {
        var backups = Get<IBackupRunRepository>();
        for (var i = 0; i < 4; i++)
        {
            await backups.AddAsync(new BackupRun(0, _profile.Id, "backup", $"C:/b/{i}.bak", "Succeeded", i == 3 ? null : i == 2, null, Now.AddHours(i - 100), 5), Ct);
        }

        Assert.Equal([null, true, false, false], (await backups.ListAsync(_profile.Id, 10, Ct)).Value.Select(b => b.Verified));
        Assert.Empty((await backups.ListAsync(_other.Id, 10, Ct)).Value);
        Assert.Equal(2, (await backups.PurgeAsync(Now.AddHours(-99), 2, Ct)).Value);
        Assert.Equal(["C:/b/3.bak", "C:/b/2.bak"], (await backups.ListAsync(null, 10, Ct)).Value.Select(b => b.Path));
    }

    [Fact]
    public async Task Tasks_AreSavedOverThemselves_AndLeaveWithTheirConnection()
    {
        var tasks = Get<ISavedTaskRepository>();
        var task = new SavedTaskDto(Guid.NewGuid(), _profile.Id.Value, "b", Enum.GetValues<SavedTaskKind>()[0], "SELECT 1");
        await tasks.SaveAsync(task, Ct);
        await tasks.SaveAsync(task with { Name = "c", Content = "SELECT 2" }, Ct);
        await tasks.SaveAsync(task with { Id = Guid.NewGuid(), Name = "a" }, Ct);

        Assert.Equal([("a", "SELECT 1"), ("c", "SELECT 2")], (await tasks.ListAsync(_profile.Id.Value, Ct)).Value.Select(t => (t.Name, t.Content)));
        Assert.Empty((await tasks.ListAsync(_other.Id.Value, Ct)).Value);

        await DeleteConnectionAsync();
        Assert.Empty((await tasks.ListAsync(_profile.Id.Value, Ct)).Value);
    }

    [Fact]
    public async Task AProject_KeepsItsLinksAndTheTrustOfItsConfiguration_AndTakesThemWithIt()
    {
        var projects = Get<IProjectRepository>();
        var project = new ProjectDto(Guid.NewGuid(), "P", "C:/p", Now);
        Assert.True((await projects.SaveAsync(project, Ct)).IsSuccess);
        Assert.True((await projects.SetLinkAsync(project.Id, "main", _profile.Id, Ct)).IsSuccess);
        Assert.True((await projects.SetLinkAsync(project.Id, "main", _other.Id, Ct)).IsSuccess);
        Assert.True((await projects.SetLinkAsync(project.Id, "Main", _profile.Id, Ct)).IsSuccess);
        Assert.True((await projects.SetTrustedConfigurationAsync(project.Id, "one", Ct)).IsSuccess);
        Assert.True((await projects.SetTrustedConfigurationAsync(project.Id, "two", Ct)).IsSuccess);

        var links = (await projects.GetLinksAsync(project.Id, Ct)).Value;
        Assert.Equal((2, _other.Id, _profile.Id), (links.Count, links["main"], links["Main"]));
        Assert.Equal("two", (await projects.GetTrustedConfigurationAsync(project.Id, Ct)).Value);

        // The connection goes and the project stays, without the link to it.
        await DeleteConnectionAsync();
        Assert.Equal(["main"], (await projects.GetLinksAsync(project.Id, Ct)).Value.Keys);
        await projects.SetLinkAsync(project.Id, "main", null, Ct);
        await projects.SetLinkAsync(project.Id, "never", null, Ct);
        Assert.Empty((await projects.GetLinksAsync(project.Id, Ct)).Value);
        await projects.SetTrustedConfigurationAsync(project.Id, null, Ct);
        Assert.Null((await projects.GetTrustedConfigurationAsync(project.Id, Ct)).Value);

        // One folder, one project.
        var twice = await projects.SaveAsync(project with { Id = Guid.NewGuid() }, Ct);
        Assert.Equal("storage.write_failed", twice.Error!.Code);
        Assert.Equal([project], (await projects.ListAsync(Ct)).Value);
    }

    [Fact]
    public async Task AnObject_IsAFavoriteOnlyOnce_ButInEachDatabase()
    {
        var favorites = Get<IFavoriteRepository>();
        var favorite = new FavoriteDto(Guid.NewGuid(), _profile.Id, "shop", "table/public/t", "Table", "t", "t", string.Empty);
        Assert.True((await favorites.SaveAsync(favorite, Ct)).IsSuccess);

        Assert.True((await favorites.SaveAsync(favorite with { Id = Guid.NewGuid() }, Ct)).IsFailure);
        Assert.True((await favorites.SaveAsync(favorite with { Id = Guid.NewGuid(), Database = "stock" }, Ct)).IsSuccess);
        Assert.True((await favorites.SaveAsync(favorite with { Label = "renamed" }, Ct)).IsSuccess);

        Assert.Equal([("stock", "t"), ("shop", "renamed")], (await favorites.ListAsync(Ct)).Value.OrderByDescending(f => f.Database).Select(f => (f.Database, f.Label)));
        await DeleteConnectionAsync();
        Assert.Empty((await favorites.ListAsync(Ct)).Value);
    }

    [Fact]
    public async Task Bookmarks_FollowTheirFileOrFolder_AndNotAnotherWithTheSameBeginning()
    {
        var projects = Get<IProjectRepository>();
        var bookmarks = Get<IScriptBookmarkRepository>();
        var project = new ProjectDto(Guid.NewGuid(), "P", "C:/p", Now);
        await projects.SaveAsync(project, Ct);
        foreach (var path in new[] { "a/x.sql", "a/b/y.sql", "ab/z.sql", "a.sql" })
        {
            await bookmarks.ReplaceFileAsync(project.Id, path, [new(Guid.NewGuid(), project.Id, path, 2, "H", "l"), new(Guid.NewGuid(), project.Id, path, 1, "H", "l")], Ct);
        }

        Assert.True((await bookmarks.MoveAsync(project.Id, "a", "n", Ct)).IsSuccess);
        Assert.Equal(["a.sql", "ab/z.sql", "n/b/y.sql", "n/x.sql"], (await bookmarks.ListAsync(project.Id, Ct)).Value.Select(b => b.Path).Distinct().Order(StringComparer.Ordinal));

        Assert.True((await bookmarks.MoveAsync(project.Id, "n", null, Ct)).IsSuccess);
        var kept = (await bookmarks.ListAsync(project.Id, Ct)).Value.Where(b => b.Path == "a.sql").ToList();
        Assert.Equal([1, 2], kept.Select(b => b.Line));

        await bookmarks.ReplaceFileAsync(project.Id, "a.sql", [kept[1] with { Line = 7 }], Ct);
        Assert.Equal([("a.sql", 7), ("ab/z.sql", 1), ("ab/z.sql", 2)], (await bookmarks.ListAsync(project.Id, Ct)).Value.Select(b => (b.Path, b.Line)));

        await projects.RemoveAsync(project.Id, Ct);
        Assert.Empty((await bookmarks.ListAsync(project.Id, Ct)).Value);
    }
}
