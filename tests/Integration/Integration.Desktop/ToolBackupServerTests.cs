using System.Data.Common;
using System.Text;
using FirebirdSql.Data.FirebirdClient;
using MongoDB.Bson;
using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.Application.Monitoring;
using MyDataAdministrator.Connectors.Firebird;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.Connectors.Redis;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.ExternalTools;
using MySqlConnector;
using Npgsql;
using StackExchange.Redis;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>
/// Backup and restore with the real programs against disposable servers (ADR-MDA-059). <c>MDA_TEST_BACKUP_TOOLS</c> is the folder
/// of the programs (on CI, wrappers that run them from the server images); without it the tests are skipped.
/// </summary>
public sealed class ToolBackupServerTests : IDisposable
{
    private const string ToolsVariable = "MDA_TEST_BACKUP_TOOLS";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("mda-backup-server-");
    private readonly string _database = "mda_backup_" + Guid.NewGuid().ToString("N")[..12];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Delete(recursive: true);

    private static (string Tools, string Server) Require(string serverVariable)
    {
        var tools = Environment.GetEnvironmentVariable(ToolsVariable);
        var server = Environment.GetEnvironmentVariable(serverVariable);
        if (string.IsNullOrWhiteSpace(tools) || string.IsNullOrWhiteSpace(server))
        {
            Assert.Skip($"{ToolsVariable} or {serverVariable} is not set.");
        }

        return (tools!, server!);
    }

    private static ConnectionProfile Profile(string endpoint, string? database, string? user) =>
        ConnectionProfile.Create(
            "backup", new ConnectorId("x"), EnvironmentKind.Test,
            user is null ? AuthenticationKind.None : AuthenticationKind.UsernamePassword, endpoint, database, user,
            null, false, false, 30, DateTimeOffset.UnixEpoch).Value;

    private async Task<string> RunAsync(IDatabaseConnector connector, ConnectionProfile profile, string tools, string password, string kind, string path)
    {
        var runner = new ExternalToolRunner(Path.Combine(_folder.FullName, "secrets"));
        var plan = ToolBackups.Plan(connector.ToolBackup!, runner, profile, kind, path, tools);
        Assert.True(plan.IsSuccess, plan.IsFailure ? plan.Error.Message : null);
        var result = await ToolBackups.RunAsync(runner, plan.Value, password.AsMemory(), Ct);
        Assert.True(result.IsSuccess && result.Value.Done, result.IsSuccess ? $"{result.Value.ErrorCode}: {result.Value.Message}" : "cancelled");
        return plan.Value.Path;
    }

    private static async Task ExecuteAsync(DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<long> CountAsync(DbConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM items";
        return Convert.ToInt64(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    // The session the application keeps open stays open here too while the program runs.
    private async Task RoundTripAsync(
        IDatabaseConnector connector, ConnectionProfile profile, string tools, string password, DbConnection open, string file)
    {
        await ExecuteAsync(open, "CREATE TABLE items (id INT PRIMARY KEY, name VARCHAR(50))");
        await ExecuteAsync(open, "INSERT INTO items VALUES (1, 'um')");
        await ExecuteAsync(open, "INSERT INTO items VALUES (2, 'dois')");
        var path = await RunAsync(connector, profile, tools, password, BackupKinds.Backup, Path.Combine(_folder.FullName, file));
        if (!connector.ToolBackup!.CanRestore)
        {
            Assert.True(new FileInfo(path).Length > 0);
            return;
        }

        await ExecuteAsync(open, "DELETE FROM items");

        await RunAsync(connector, profile, tools, password, BackupKinds.Restore, path);

        Assert.Equal(2, await CountAsync(open));
    }

    [Fact]
    public async Task PostgreSql_BackupAndRestore()
    {
        var (tools, server) = Require("MDA_TEST_POSTGRES");
        var admin = new NpgsqlConnectionStringBuilder(server) { Pooling = false };
        await using var master = new NpgsqlConnection(admin.ConnectionString);
        await master.OpenAsync(Ct);
        await ExecuteAsync(master, $"CREATE DATABASE {_database}");
        try
        {
            await using var open = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = _database }.ConnectionString);
            await open.OpenAsync(Ct);
            await RoundTripAsync(
                new PostgreSqlConnector(TimeProvider.System), Profile($"{admin.Host}:{admin.Port}", _database, admin.Username), tools, admin.Password!, open, "pg.dump");
        }
        finally
        {
            await ExecuteAsync(master, $"DROP DATABASE IF EXISTS {_database} WITH (FORCE)");
        }
    }

    [Theory]
    [InlineData("MDA_TEST_MYSQL", false)]
    [InlineData("MDA_TEST_MARIADB", true)]
    public async Task MySqlFamily_BackupAndRestore(string variable, bool mariaDb)
    {
        var (tools, server) = Require(variable);
        var admin = new MySqlConnectionStringBuilder(server) { Pooling = false };
        await using var master = new MySqlConnection(admin.ConnectionString);
        await master.OpenAsync(Ct);
        await ExecuteAsync(master, $"CREATE DATABASE {_database}");
        try
        {
            await using var open = new MySqlConnection(new MySqlConnectionStringBuilder(admin.ConnectionString) { Database = _database }.ConnectionString);
            await open.OpenAsync(Ct);
            IDatabaseConnector connector = mariaDb ? new MariaDbConnector(TimeProvider.System) : new MySqlServerConnector(TimeProvider.System);
            await RoundTripAsync(connector, Profile($"{admin.Server}:{admin.Port}", _database, admin.UserID), tools, admin.Password, open, "dump.sql");
        }
        finally
        {
            await ExecuteAsync(master, $"DROP DATABASE IF EXISTS {_database}");
        }
    }

    [Fact]
    public async Task Firebird_Backup()
    {
        var (tools, server) = Require("MDA_TEST_FIREBIRD");
        var admin = new FbConnectionStringBuilder(server) { Pooling = false };
        admin.Database = admin.Database[..(admin.Database.LastIndexOf('/') + 1)] + _database + ".fdb";
        FbConnection.CreateDatabase(admin.ConnectionString, overwrite: true);
        try
        {
            await using var open = new FbConnection(admin.ConnectionString);
            await open.OpenAsync(Ct);
            await RoundTripAsync(
                new FirebirdConnector(TimeProvider.System), Profile($"{admin.DataSource}:{admin.Port}", admin.Database, admin.UserID), tools, admin.Password, open, "base.fbk");
        }
        finally
        {
            FbConnection.ClearAllPools();
            FbConnection.DropDatabase(admin.ConnectionString);
        }
    }

    [Fact]
    public async Task MongoDb_Backup()
    {
        var (tools, server) = Require("MDA_TEST_MONGODB");
        var client = new MongoClient("mongodb://" + server);
        await client.GetDatabase(_database).GetCollection<BsonDocument>("items").InsertOneAsync(new BsonDocument("name", "um"), cancellationToken: Ct);
        try
        {
            var path = await RunAsync(
                new MongoDbConnector(TimeProvider.System), Profile(server, _database, null), tools, string.Empty, BackupKinds.Backup, Path.Combine(_folder.FullName, "mongo.archive"));

            Assert.Contains("items", Encoding.Latin1.GetString(await File.ReadAllBytesAsync(path, Ct)), StringComparison.Ordinal);
        }
        finally
        {
            await client.DropDatabaseAsync(_database, Ct);
        }
    }

    [Theory]
    [InlineData("MDA_TEST_REDIS", false)]
    [InlineData("MDA_TEST_VALKEY", true)]
    public async Task Redis_Snapshot(string variable, bool valkey)
    {
        var (tools, server) = Require(variable);
        await using var redis = await ConnectionMultiplexer.ConnectAsync(server);
        await redis.GetDatabase().StringSetAsync(_database, "um");
        try
        {
            IDatabaseConnector connector = valkey ? new ValkeyConnector(TimeProvider.System) : new RedisConnector(TimeProvider.System);
            var path = await RunAsync(connector, Profile(server, null, null), tools, string.Empty, BackupKinds.Backup, Path.Combine(_folder.FullName, "dump.rdb"));

            var bytes = await File.ReadAllBytesAsync(path, Ct);
            Assert.Contains(_database, Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
        }
        finally
        {
            await redis.GetDatabase().KeyDeleteAsync(_database);
        }
    }
}
