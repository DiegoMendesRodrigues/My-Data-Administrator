using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Desktop;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Compare;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>
/// The real composition root: every registration validates at build time and the first vertical
/// flow (EFT stage 1) works end to end against a SQLite file.
/// </summary>
public sealed partial class DesktopCompositionTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-desktop", Guid.NewGuid().ToString("N"));
    private IHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string TargetPath => Path.Combine(_directory, "target.db");

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        await using (var connection = new SqliteConnection($"Data Source={TargetPath};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE customers (id INTEGER PRIMARY KEY, name TEXT); INSERT INTO customers (name) VALUES ('Ana'), ('Bruno');";
            await command.ExecuteNonQueryAsync(Ct);
        }

        _host = DesktopHost.Build([], new AppPaths(Path.Combine(_directory, "data")));
        await _host.StartAsync(Ct);
        await using var scope = _host.Services.CreateAsyncScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct)).IsSuccess);
    }

    [Fact]
    public void TheDataFolderIsOnlyForItsUser()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "On Windows the folder inherits the permissions of the user profile.");
        var paths = new AppPaths(Path.Combine(_directory, "private"));

        paths.EnsureDataDirectory();

        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(paths.DataDirectory));
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync(CancellationToken.None);
        if (_host is IAsyncDisposable disposable)
        {
            await disposable.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();
        // Objects of Git are read-only on Windows.
        foreach (var file in new DirectoryInfo(_directory).EnumerateFiles("*", SearchOption.AllDirectories).Where(f => f.IsReadOnly))
        {
            file.IsReadOnly = false;
        }

        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void EveryRegisteredConnector_HasAnExplicitSqlDialect()
    {
        // A connector added later without a dialect would silently run with the conservative ansi lexer.
        var dialects = _host.Services.GetRequiredService<ISqlDialectRegistry>();
        var connectors = _host.Services.GetRequiredService<IConnectorRegistry>().GetAll();

        Assert.NotEmpty(connectors);
        Assert.All(connectors, c => Assert.True(dialects.IsMapped(c.Id), $"Connector '{c.Id}' has no SQL dialect."));
    }

    private Task<T> RunAsync<TUseCase, T>(Func<TUseCase, Task<T>> action)
        where TUseCase : notnull =>
        RunScopedAsync(action);

    private async Task<T> RunScopedAsync<TUseCase, T>(Func<TUseCase, Task<T>> action)
        where TUseCase : notnull
    {
        await using var scope = _host.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TUseCase>());
    }

    [Fact]
    public void Host_ResolvesPortsForThisOperatingSystem()
    {
        var services = _host.Services;

        Assert.Contains(services.GetRequiredService<IConnectorRegistry>().GetAll(), d => d.Id == "sqlite");
        Assert.NotNull(services.GetRequiredService<ISessionManager>());
        Assert.NotNull(services.GetRequiredService<ShellViewModel>());
        var store = services.GetRequiredService<ISecretStore>();
        var expected = OperatingSystem.IsWindows() ? "WindowsCredentialStore" : OperatingSystem.IsLinux() ? "SecretServiceStore" : "UnavailableSecretStore";
        Assert.Equal(expected, store.GetType().Name);
    }

    [Fact]
    public async Task FirstVerticalFlow_CreateTestOpenBrowseQueryClose()
    {
        var created = (await RunAsync<ICreateConnectionUseCase, Result<ConnectionProfileDto>>(u => u.ExecuteAsync(
            new CreateConnectionRequest("Clientes", "sqlite", "Local", "None", TargetPath, null, null, null, false, false, 15), Ct))).Value;
        Assert.False(created.HasStoredSecret);

        var listed = (await RunAsync<IListConnectionsUseCase, Result<IReadOnlyList<ConnectionProfileDto>>>(u => u.ExecuteAsync(Ct))).Value;
        Assert.Equal(created.Id, Assert.Single(listed).Id);

        var tested = (await RunAsync<ITestConnectionUseCase, Result<ConnectionTestDto>>(u => u.ExecuteAsync(created.Id, Ct))).Value;
        Assert.True(tested.Succeeded, tested.ErrorMessage);
        Assert.Equal("target.db", tested.ServerIdentity);

        var session = (await RunAsync<IOpenSessionUseCase, Result<Domain.Connections.SessionDescriptor>>(u => u.ExecuteAsync(created.Id, Ct))).Value;
        var sessionId = session.SessionId.Value;

        var schemas = (await RunAsync<IListMetadataUseCase, Result<IReadOnlyList<DatabaseObject>>>(u =>
            u.ExecuteAsync(sessionId, new MetadataQuery(null, null, null, 50, null), Ct))).Value;
        var tables = (await RunAsync<IListMetadataUseCase, Result<IReadOnlyList<DatabaseObject>>>(u =>
            u.ExecuteAsync(sessionId, new MetadataQuery(schemas.Single().Id, DatabaseObjectKind.Table, null, 50, null), Ct))).Value;
        Assert.Equal("customers", Assert.Single(tables).Name);

        var query = (await RunAsync<IExecuteQueryUseCase, Result<QueryExecutionSummaryDto>>(u => u.ExecuteAsync(
            new QueryExecutionRequest(sessionId, "SELECT name FROM customers ORDER BY id", QueryExecutionMode.Script, null, new Dictionary<string, object?>()),
            null,
            Ct))).Value;
        Assert.True(query.Succeeded, query.ErrorMessage);
        Assert.Equal(["Ana", "Bruno"], query.ResultPages.Single().Rows.Select(r => r[0]));

        Assert.True((await RunAsync<ICloseSessionUseCase, Result<Unit>>(u => u.ExecuteAsync(sessionId, Ct))).IsSuccess);
        Assert.Empty(_host.Services.GetRequiredService<ISessionManager>().GetActiveSessions());
    }

    [Fact]
    public async Task ReadOnlyConnection_BlocksWritesInTheApplicationLayer()
    {
        var created = (await RunAsync<ICreateConnectionUseCase, Result<ConnectionProfileDto>>(u => u.ExecuteAsync(
            new CreateConnectionRequest("Somente leitura", "sqlite", "Production", "None", TargetPath, null, null, null, true, false, 15), Ct))).Value;
        var session = (await RunAsync<IOpenSessionUseCase, Result<Domain.Connections.SessionDescriptor>>(u => u.ExecuteAsync(created.Id, Ct))).Value;

        var blocked = await RunAsync<IExecuteQueryUseCase, Result<QueryExecutionSummaryDto>>(u => u.ExecuteAsync(
            new QueryExecutionRequest(session.SessionId.Value, "DELETE FROM customers", QueryExecutionMode.Script, null, new Dictionary<string, object?>()),
            null,
            Ct));

        Assert.True(blocked.IsFailure);
        Assert.Equal("query.read_only_violation", blocked.Error.Code);
    }

    [Fact]
    public async Task CopyDatabase_FillsTheEmptyTablesParentsFirst()
    {
        const string Schema = "CREATE TABLE zz_owners (id INTEGER PRIMARY KEY, name TEXT); CREATE TABLE accounts (id INTEGER PRIMARY KEY, owner INTEGER NOT NULL REFERENCES zz_owners (id), ok INTEGER);";
        async Task<Guid> OpenAsync(string name, string sql)
        {
            var path = Path.Combine(_directory, name + ".db");
            await using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                await connection.OpenAsync(Ct);
                await using var command = connection.CreateCommand();
                command.CommandText = sql;
                await command.ExecuteNonQueryAsync(Ct);
            }

            var created = (await RunAsync<ICreateConnectionUseCase, Result<ConnectionProfileDto>>(u => u.ExecuteAsync(
                new CreateConnectionRequest(name, "sqlite", "Local", "None", path, null, null, null, false, false, 15), Ct))).Value;
            return (await RunAsync<IOpenSessionUseCase, Result<Domain.Connections.SessionDescriptor>>(u => u.ExecuteAsync(created.Id, Ct))).Value.SessionId.Value;
        }

        var source = await OpenAsync("from", Schema + "INSERT INTO zz_owners VALUES (1, 'Ana'), (2, 'Bruno'); INSERT INTO accounts VALUES (10, 1, 1), (11, 2, 0), (12, 2, NULL);");
        var target = await OpenAsync("to", Schema);
        var request = new Application.Contracts.Transfer.CopyDatabaseRequest(source, target);

        var asked = await RunAsync<ICopyDatabaseUseCase, Result<Application.Contracts.Transfer.CopyDatabaseReportDto>>(u => u.ExecuteAsync(request, null, Ct));
        Assert.True(asked.IsSuccess, asked.Error?.Code);
        Assert.Equal((2, 5L), (asked.Value.Tables, asked.Value.SourceRows));
        var report = (await RunAsync<ICopyDatabaseUseCase, Result<Application.Contracts.Transfer.CopyDatabaseReportDto>>(u => u.ExecuteAsync(
            request with { ConfirmationToken = asked.Value.Confirmation!.Token }, null, Ct))).Value;

        Assert.True(report.Applied, report.Message);
        Assert.Equal(5, report.RowsCopied);
        var again = await RunAsync<ICopyDatabaseUseCase, Result<Application.Contracts.Transfer.CopyDatabaseReportDto>>(u => u.ExecuteAsync(request, null, Ct));
        Assert.Equal("copy.target_not_empty", again.Value.ErrorCode);

        var replace = request with { ReplaceTarget = true };
        var warned = (await RunAsync<ICopyDatabaseUseCase, Result<Application.Contracts.Transfer.CopyDatabaseReportDto>>(u => u.ExecuteAsync(replace, null, Ct))).Value;
        Assert.Equal(5, warned.Details.Sum(d => d.TargetRows));
        var replaced = (await RunAsync<ICopyDatabaseUseCase, Result<Application.Contracts.Transfer.CopyDatabaseReportDto>>(u => u.ExecuteAsync(
            replace with { ConfirmationToken = warned.Confirmation!.Token }, null, Ct))).Value;
        Assert.True(replaced.Applied, replaced.Message);
        Assert.Equal(5, replaced.RowsCopied);
    }

    [Fact]
    public async Task CopyDatabase_BetweenSqlServerDatabases_KeepsTheIdentityValues()
    {
        var server = Environment.GetEnvironmentVariable("MDA_TEST_SQLSERVER");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(server) || !server.Contains("(localdb)", StringComparison.OrdinalIgnoreCase), "MDA_TEST_SQLSERVER is not a LocalDB.");
        const string Schema = "CREATE TABLE zz_owners (id int IDENTITY PRIMARY KEY, name nvarchar(50)); CREATE TABLE accounts (id int IDENTITY PRIMARY KEY, owner int NOT NULL REFERENCES zz_owners (id), ok bit);";
        var names = new[] { "mda_from_" + Guid.NewGuid().ToString("N"), "mda_to_" + Guid.NewGuid().ToString("N") };

        async Task RunSqlAsync(string database, string sql)
        {
            await using var connection = new SqlConnection($"{server};Initial Catalog={database};Pooling=False");
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(Ct);
        }

        try
        {
            var sessions = new List<Guid>();
            foreach (var name in names)
            {
                await RunSqlAsync("master", $"CREATE DATABASE [{name}]");
                await RunSqlAsync(name, Schema);
                var created = await RunAsync<ICreateConnectionUseCase, Result<ConnectionProfileDto>>(u => u.ExecuteAsync(
                    new CreateConnectionRequest(name, "sqlserver", "Local", "Integrated", @"(localdb)\MSSQLLocalDB", name, null, null, false, false, 30), Ct));
                Assert.True(created.IsSuccess, created.Error?.Message);
                var opened = await RunAsync<IOpenSessionUseCase, Result<Domain.Connections.SessionDescriptor>>(u => u.ExecuteAsync(created.Value.Id, Ct));
                Assert.True(opened.IsSuccess, opened.Error?.Message);
                sessions.Add(opened.Value.SessionId.Value);
            }

            await RunSqlAsync(names[0], "SET IDENTITY_INSERT zz_owners ON; INSERT INTO zz_owners (id, name) VALUES (7, 'Ana'), (9, 'Bruno'); SET IDENTITY_INSERT zz_owners OFF; INSERT INTO accounts (owner, ok) VALUES (7, 1), (9, 0);");
            var request = new Application.Contracts.Transfer.CopyDatabaseRequest(sessions[0], sessions[1]);
            var clock = System.Diagnostics.Stopwatch.StartNew();

            var asked = await RunAsync<ICopyDatabaseUseCase, Result<Application.Contracts.Transfer.CopyDatabaseReportDto>>(u => u.ExecuteAsync(request, null, Ct));
            Assert.True(asked.IsSuccess, asked.Error?.Message);
            var report = (await RunAsync<ICopyDatabaseUseCase, Result<Application.Contracts.Transfer.CopyDatabaseReportDto>>(u => u.ExecuteAsync(
                request with { ConfirmationToken = asked.Value.Confirmation!.Token }, null, Ct))).Value;

            Assert.True(report.Applied, report.ErrorCode + " " + report.Message);
            Assert.Equal(4, report.RowsCopied);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), clock.Elapsed.ToString());

            var replace = request with { ReplaceTarget = true };
            var warned = (await RunAsync<ICopyDatabaseUseCase, Result<Application.Contracts.Transfer.CopyDatabaseReportDto>>(u => u.ExecuteAsync(replace, null, Ct))).Value;
            var replaced = (await RunAsync<ICopyDatabaseUseCase, Result<Application.Contracts.Transfer.CopyDatabaseReportDto>>(u => u.ExecuteAsync(
                replace with { ConfirmationToken = warned.Confirmation!.Token }, null, Ct))).Value;
            Assert.True(replaced.Applied, replaced.ErrorCode + " " + replaced.Message);
            Assert.Equal(4, replaced.RowsCopied);
        }
        finally
        {
            SqlConnection.ClearAllPools();
            foreach (var name in names)
            {
                await RunSqlAsync("master", $"IF DB_ID('{name}') IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END");
            }
        }
    }

    [Fact]
    public async Task Transfer_OfOneHundredThousandRows_CopiesEverythingWithAReport_AndAFailureUndoesAll()
    {
        var sourcePath = Path.Combine(_directory, "source.db");
        var destinationPath = Path.Combine(_directory, "destination.db");
        await using (var connection = new SqliteConnection($"Data Source={sourcePath};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE big (id INTEGER PRIMARY KEY, name TEXT, amount NUMERIC, at TEXT);
                WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 100000)
                INSERT INTO big SELECT i, 'row ' || i, i / 4.0, '2026-12-21T10:30:45.1234567-03:00' FROM n;
                """;
            await command.ExecuteNonQueryAsync(Ct);
        }

        await using (var connection = new SqliteConnection($"Data Source={destinationPath};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE big (id INTEGER PRIMARY KEY, name TEXT, amount NUMERIC, at TEXT); CREATE TABLE strict_big (id INTEGER PRIMARY KEY, name TEXT CHECK (name <> 'row 99999'));";
            await command.ExecuteNonQueryAsync(Ct);
        }

        async Task<Guid> OpenAsync(string name, string path)
        {
            var created = (await RunAsync<ICreateConnectionUseCase, Result<ConnectionProfileDto>>(u => u.ExecuteAsync(
                new CreateConnectionRequest(name, "sqlite", "Local", "None", path, null, null, null, false, false, 15), Ct))).Value;
            return (await RunAsync<IOpenSessionUseCase, Result<Domain.Connections.SessionDescriptor>>(u => u.ExecuteAsync(created.Id, Ct))).Value.SessionId.Value;
        }

        var source = await OpenAsync("Origem", sourcePath);
        var destination = await OpenAsync("Destino", destinationPath);
        var request = new Application.Contracts.Transfer.TransferRequest(source, "table/main/big", destination, "table/main/big");

        var asked = (await RunAsync<ITransferTableUseCase, Result<Application.Contracts.Transfer.TransferReportDto>>(u => u.ExecuteAsync(request, null, Ct))).Value;
        Assert.False(asked.Applied);
        Assert.Equal(100_000, asked.Analysis.SourceRows);
        var report = (await RunAsync<ITransferTableUseCase, Result<Application.Contracts.Transfer.TransferReportDto>>(u => u.ExecuteAsync(
            request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct))).Value;

        Assert.True(report.Applied, report.Message);
        Assert.Equal((100_000, 100_000, true), (report.RowsRead, report.RowsInserted, report.Transactional));
        await using (var connection = new SqliteConnection($"Data Source={destinationPath};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*), SUM(amount), MIN(at), MAX(name) FROM big";
            await using var reader = await command.ExecuteReaderAsync(Ct);
            Assert.True(await reader.ReadAsync(Ct));
            Assert.Equal(100_000, reader.GetInt64(0));
            Assert.Equal(1_250_012_500.0, reader.GetDouble(1), 0);
            Assert.Equal("2026-12-21T10:30:45.1234567-03:00", reader.GetString(2));
        }

        // A value the destination refuses in the middle undoes every row that was already written.
        var strictRequest = request with { TargetObjectId = "table/main/strict_big", Mapping = [new("id", "id"), new("name", "name")] };
        var strictAsked = (await RunAsync<ITransferTableUseCase, Result<Application.Contracts.Transfer.TransferReportDto>>(u => u.ExecuteAsync(strictRequest, null, Ct))).Value;
        var failed = (await RunAsync<ITransferTableUseCase, Result<Application.Contracts.Transfer.TransferReportDto>>(u => u.ExecuteAsync(
            strictRequest with { ConfirmationToken = strictAsked.Confirmation!.Token }, null, Ct))).Value;

        Assert.False(failed.Applied);
        Assert.Equal(0, failed.RowsInserted);
        Assert.NotNull(failed.FailedRow);
        await using (var connection = new SqliteConnection($"Data Source={destinationPath};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM strict_big";
            Assert.Equal(0L, await command.ExecuteScalarAsync(Ct));
        }
    }

    /// <summary>One thread that runs everything posted to it, as the thread of the interface does.</summary>
    private sealed class UiThread : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public static Task RunAsync(Func<Task> action) => Task.Factory.StartNew(
            () =>
            {
                var context = new UiThread();
                SetSynchronizationContext(context);
                var work = action();
                work.ContinueWith(_ => context._queue.CompleteAdding(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
                foreach (var (callback, state) in context._queue.GetConsumingEnumerable())
                {
                    callback(state);
                }

                work.GetAwaiter().GetResult();
            },
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ComparePage_SynchronizesTheStructure_AndThenBringsTheRows_EvenWhenTheSessionsAreClosed(bool closeSessions)
    {
        async Task<long> ScalarAsync(string name, string sql)
        {
            await using var connection = new SqliteConnection($"Data Source={Path.Combine(_directory, name + ".db")};Pooling=False");
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            return Convert.ToInt64(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
        }

        foreach (var (name, sql) in new[]
        {
            ("a-source", "CREATE TABLE vaults (id INTEGER PRIMARY KEY, name TEXT); CREATE TABLE records (id INTEGER PRIMARY KEY, vault INTEGER NOT NULL REFERENCES vaults (id)); INSERT INTO vaults VALUES (1, 'x'), (2, 'y'); INSERT INTO records VALUES (1, 1), (2, 2), (3, 2);"),
            ("b-target", "CREATE TABLE vaults (id INTEGER PRIMARY KEY, name TEXT);"),
        })
        {
            var path = Path.Combine(_directory, name + ".db");
            await using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                await connection.OpenAsync(Ct);
                await using var command = connection.CreateCommand();
                command.CommandText = sql;
                await command.ExecuteNonQueryAsync(Ct);
            }

            Assert.True((await RunAsync<ICreateConnectionUseCase, Result<ConnectionProfileDto>>(u => u.ExecuteAsync(
                new CreateConnectionRequest(name, "sqlite", "Local", "None", path, null, null, null, false, false, 15), Ct))).IsSuccess);
        }

        await UiThread.RunAsync(async () =>
        {
            // The shell tells the pages about closed sessions, and lets them open new ones.
            Assert.NotNull(_host.Services.GetRequiredService<ShellViewModel>());
            var workspaces = _host.Services.GetRequiredService<WorkspaceHost>();
            async Task CloseSessionsAsync()
            {
                foreach (var workspace in closeSessions ? workspaces.Workspaces.ToArray() : [])
                {
                    await workspace.CloseCommand.ExecuteAsync(null);
                }
            }

            var connections = _host.Services.GetRequiredService<ConnectionsViewModel>();
            await connections.RefreshCommand.ExecuteAsync(null);
            foreach (var connection in connections.Connections)
            {
                await connection.OpenCommand.ExecuteAsync(null);
            }

            var page = _host.Services.GetRequiredService<CompareViewModel>();
            await page.OnNavigatedToAsync();
            page.Desired = page.Sources.Single(s => s.Label.Contains("a-source", StringComparison.Ordinal));
            page.Current = page.Sources.Single(s => s.Label.Contains("b-target", StringComparison.Ordinal));
            page.ReplaceTarget = true;
            await CloseSessionsAsync();
            await page.CompareCommand.ExecuteAsync(null);
            await CloseSessionsAsync();
            await page.ApplyCommand.ExecuteAsync(null);
            Assert.True(page.HasPendingConfirmation, page.Status);
            await CloseSessionsAsync();

            await page.ConfirmApplyCommand.ExecuteAsync(null);

            Assert.Equal($"{Strings.Format(Strings.CompareApplied, 1)} {Strings.Format(Strings.CompareCopyDone, 5, 2)}", page.Status);
            Assert.False(page.StatusIsError);
            Assert.All(page.Summary, r => Assert.Equal(Strings.CompareSummaryCopied, r.State));

            // Now the target has rows: they are listed, and replaced only after the answer.
            await CloseSessionsAsync();
            await page.CopyDataCommand.ExecuteAsync(null);
            Assert.Contains("records (3)", page.PendingCopyText, StringComparison.Ordinal);
            await CloseSessionsAsync();
            await page.ConfirmCopyCommand.ExecuteAsync(null);
            Assert.Equal(Strings.Format(Strings.CompareCopyDone, 5, 2), page.Status);
        });

        Assert.Equal(2, await ScalarAsync("b-target", "SELECT COUNT(*) FROM vaults"));
        Assert.Equal(3, await ScalarAsync("b-target", "SELECT COUNT(*) FROM records"));
    }
}
