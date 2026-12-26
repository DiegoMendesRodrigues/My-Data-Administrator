using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Desktop;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;
using MySqlConnector;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>The batch transfer (ADR-MDA-073) with rows against disposable servers; only the CI job with containers runs it.</summary>
public sealed partial class DesktopCompositionTests
{
    // CI has no desktop keyring: the server passwords live in memory for the test.
    private sealed class MemorySecrets : ISecretStore
    {
        private readonly ConcurrentDictionary<string, string> _secrets = new(StringComparer.Ordinal);

        public Task<Result<SecretReference>> StoreAsync(ReadOnlyMemory<char> secret, CancellationToken cancellationToken)
        {
            var reference = new SecretReference("memory", Guid.NewGuid().ToString());
            _secrets[reference.Key] = new string(secret.Span);
            return Task.FromResult(Result<SecretReference>.Success(reference));
        }

        public Task<Result<SecretLease>> AcquireAsync(SecretReference reference, CancellationToken cancellationToken) =>
            Task.FromResult(Result<SecretLease>.Success(new SecretLease(_secrets[reference.Key].ToCharArray())));

        public Task<Result<Unit>> DeleteAsync(SecretReference reference, CancellationToken cancellationToken)
        {
            _secrets.TryRemove(reference.Key, out _);
            return Task.FromResult(Result.Success());
        }
    }

    private async Task UseMemorySecretsAsync()
    {
        await _host.StopAsync(Ct);
        if (_host is IAsyncDisposable disposable)
        {
            await disposable.DisposeAsync();
        }

        _host = DesktopHost.Build(
            [], new AppPaths(Path.Combine(_directory, "data")), services => services.AddSingleton<ISecretStore, MemorySecrets>());
        await _host.StartAsync(Ct);
    }

    // SQL Server writes host,port; the profile takes host:port.
    private static string ServerAddress(string connector, string endpoint) =>
        connector == "sqlserver" ? endpoint.Replace(',', ':') : endpoint;

    private async Task<Guid> OpenServerAsync(string connector, string endpoint, string database, string user, string password)
    {
        var created = await RunAsync<ICreateConnectionUseCase, Result<ConnectionProfileDto>>(u => u.ExecuteAsync(
            new CreateConnectionRequest(Guid.NewGuid().ToString("N"), connector, "Local", "UsernamePassword", ServerAddress(connector, endpoint), database, user, password, false, false, 30), Ct));
        Assert.True(created.IsSuccess, created.Error?.Message);
        var opened = await RunAsync<IOpenSessionUseCase, Result<SessionDescriptor>>(u => u.ExecuteAsync(created.Value.Id, Ct));
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        return opened.Value.SessionId.Value;
    }

    private static async Task<long> ScalarAsync(DbConnection connection, string sql)
    {
        await using (connection)
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            return Convert.ToInt64(await command.ExecuteScalarAsync(Ct), CultureInfo.InvariantCulture);
        }
    }

    [Theory]
    [InlineData("postgresql", "MDA_TEST_POSTGRES")]
    [InlineData("mysql", "MDA_TEST_MYSQL")]
    [InlineData("mariadb", "MDA_TEST_MARIADB")]
    public async Task BatchTransfer_ToAServer_AndBetweenItsDatabases_CopiesTheRows(string connector, string variable)
    {
        var admin = TestServers.ConnectionString(variable, "batch transfer tests");
        await UseMemorySecretsAsync();
        var postgres = connector == "postgresql";
        Func<string?, DbConnection> connect = database => postgres
            ? new NpgsqlConnection(new NpgsqlConnectionStringBuilder(admin) { Pooling = false, Database = database ?? "postgres" }.ConnectionString)
            : new MySqlConnection(new MySqlConnectionStringBuilder(admin) { Pooling = false, Database = database ?? string.Empty }.ConnectionString);
        var npgsql = postgres ? new NpgsqlConnectionStringBuilder(admin) : null;
        var mysql = postgres ? null : new MySqlConnectionStringBuilder(admin);
        var endpoint = postgres ? $"{npgsql!.Host}:{npgsql.Port}" : $"{mysql!.Server}:{mysql.Port}";
        var (user, password) = postgres ? (npgsql!.Username!, npgsql.Password!) : (mysql!.UserID, mysql.Password);
        var names = new[] { "mda_batch_" + Guid.NewGuid().ToString("N"), "mda_batch_" + Guid.NewGuid().ToString("N") };

        try
        {
            foreach (var name in names)
            {
                await SqlAsync(connect(null), $"CREATE DATABASE {name}");
            }

            var source = await SqliteAsync("for-" + connector + ".db", BatchSchema + BatchCycle + BatchRows + CycleRows);
            var first = await OpenServerAsync(connector, endpoint, names[0], user, password);

            var (_, done) = await BatchAsync(source, first, "orders", "node", "egg");

            Assert.True(done.Applied, Failures(done));
            Assert.Equal(9, done.Units.Sum(u => u.RowsCopied));
            Assert.Equal(3, await ScalarAsync(connect(names[0]), "SELECT COUNT(*) FROM orders"));

            var second = await OpenServerAsync(connector, endpoint, names[1], user, password);
            var (_, copied) = await BatchAsync(first, second, "orders", "node", "egg", "hen");

            Assert.True(copied.Applied, Failures(copied));
            Assert.Equal(9, copied.Units.Sum(u => u.RowsCopied));
            Assert.Equal(3, await ScalarAsync(connect(names[1]), "SELECT COUNT(*) FROM orders"));

            // A row the target refuses (SQLite does not enforce the length, the server does): nothing of the unit stays, by
            // transaction or by dropping what was just created. A CHECK would not do: the checks of SQLite are not read.
            var broken = await SqliteAsync("broken-" + connector + ".db", """
                CREATE TABLE refused (id INTEGER PRIMARY KEY, name VARCHAR(5));
                INSERT INTO refused VALUES (1, 'ok'), (2, 'too long for it');
                """);
            var (_, failed) = await BatchAsync(broken, second, "refused");

            Assert.Equal(BatchUnitStatus.Failed, Assert.Single(failed.Units).Status);
            Assert.Equal(0, await ScalarAsync(
                connect(names[1]),
                "SELECT COUNT(*) FROM information_schema.tables WHERE table_name = 'refused' AND table_schema = " + (postgres ? "'public'" : $"'{names[1]}'")));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            foreach (var name in names)
            {
                await SqlAsync(connect(null), $"DROP DATABASE IF EXISTS {name}" + (postgres ? " WITH (FORCE)" : string.Empty));
            }
        }
    }
}
