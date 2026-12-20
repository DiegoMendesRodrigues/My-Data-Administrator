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
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>
/// The real composition root: every registration validates at build time and the first vertical
/// flow (EFT stage 1) works end to end against a SQLite file.
/// </summary>
public sealed class DesktopCompositionTests : IAsyncLifetime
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

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync(CancellationToken.None);
        if (_host is IAsyncDisposable disposable)
        {
            await disposable.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();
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
}
