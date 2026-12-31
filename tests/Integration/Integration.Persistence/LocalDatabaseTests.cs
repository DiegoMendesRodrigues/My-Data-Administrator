using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;

namespace MyDataAdministrator.IntegrationTests.Persistence;

public sealed class LocalDatabaseTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 19, 15, 30, 0, TimeSpan.Zero));

    private string DatabasePath => Path.Combine(_directory, "mda.db");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory))
        {
            TestFolder.Delete(_directory);
        }
    }

    private ServiceProvider BuildServices(string? databasePath = null) =>
        new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton<TimeProvider>(_time)
            .AddMdaPersistence(new LocalStorageOptions(databasePath ?? DatabasePath))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    private static async Task<Result<Unit>> InitializeAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct);
    }

    private ConnectionProfile NewProfile(string name = "Sales", SecretReference? secret = null) =>
        ConnectionProfile.Create(
            name, new ConnectorId("sqlite"), EnvironmentKind.Production, AuthenticationKind.UsernamePassword,
            "db.local:5432", "sales", "ana", secret, readOnly: true, requireTls: true, 20, _time.GetUtcNow()).Value;

    [Fact]
    public async Task Initialize_CreatesDatabaseWithSchemaAndIsIdempotent()
    {
        using var services = BuildServices();

        Assert.True((await InitializeAsync(services)).IsSuccess);
        Assert.True((await InitializeAsync(services)).IsSuccess);

        Assert.True(File.Exists(DatabasePath));
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MdaDbContext>();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
        Assert.Empty(Directory.GetFiles(_directory, "*.bak"));
    }

    [Fact]
    public async Task Initialize_OnLinux_KeepsTheDatabaseAndItsCopyToTheUser()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows takes the permissions of the folder.");
        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode onlyUser = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            Directory.CreateDirectory(_directory);
            await File.WriteAllBytesAsync(DatabasePath, [], Ct);
            File.SetUnixFileMode(DatabasePath, onlyUser | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            using var services = BuildServices();

            Assert.True((await InitializeAsync(services)).IsSuccess);
            var copy = Path.Combine(_directory, "copy.db");
            LocalDatabaseCopy.Copy(DatabasePath, copy);

            Assert.Equal(onlyUser, File.GetUnixFileMode(DatabasePath));
            Assert.Equal(onlyUser, File.GetUnixFileMode(copy));
        }
    }

    [Fact]
    public async Task Repository_RoundTripsProfileWithSecretReferenceOnly()
    {
        using var services = BuildServices();
        await InitializeAsync(services);
        var original = NewProfile(secret: new SecretReference("os", "mda/42"));

        await using (var scope = services.CreateAsyncScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
            Assert.True((await repo.AddAsync(original, Ct)).IsSuccess);
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
            var loaded = (await repo.GetAsync(original.Id, Ct)).Value;

            Assert.Equal(original.Id, loaded.Id);
            Assert.Equal("Sales", loaded.Name);
            Assert.Equal(EnvironmentKind.Production, loaded.Environment);
            Assert.Equal(AuthenticationKind.UsernamePassword, loaded.Authentication);
            Assert.Equal(new SecretReference("os", "mda/42"), loaded.Secret);
            Assert.True(loaded.ReadOnly);
            Assert.Equal(20, loaded.ConnectTimeoutSeconds);
            Assert.Equal(original.CreatedAtUtc, loaded.CreatedAtUtc);
            Assert.Single((await repo.ListAsync(Ct)).Value);
        }
    }

    [Fact]
    public async Task Repository_UpdatesAndDeletesProfilesWithGroup()
    {
        using var services = BuildServices();
        await InitializeAsync(services);
        var original = NewProfile();

        await using (var scope = services.CreateAsyncScope())
        {
            Assert.True((await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>().AddAsync(original, Ct)).IsSuccess);
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
            var loaded = (await repo.GetAsync(original.Id, Ct)).Value;
            Assert.True(loaded.Update(
                "Sales EU", EnvironmentKind.Staging, AuthenticationKind.UsernamePassword, "db-eu:5432", null, "bia",
                readOnly: false, requireTls: true, 30, "Europa", _time.GetUtcNow().AddHours(1),
                new Dictionary<string, string> { ["region"] = "sa-east-1" }).IsSuccess);
            loaded.ReplaceSecret(new SecretReference("os", "mda/43"), _time.GetUtcNow().AddHours(1));
            Assert.True((await repo.UpdateAsync(loaded, Ct)).IsSuccess);
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
            var loaded = (await repo.GetAsync(original.Id, Ct)).Value;
            Assert.Equal(("Sales EU", EnvironmentKind.Staging, "db-eu:5432", (string?)null, "Europa", 30), (loaded.Name, loaded.Environment, loaded.Endpoint, loaded.DatabaseOrCatalog, loaded.Group, loaded.ConnectTimeoutSeconds));
            Assert.Equal(new SecretReference("os", "mda/43"), loaded.Secret);
            Assert.Equal("sa-east-1", Assert.Single(loaded.ProviderOptions).Value);
            Assert.Equal(original.CreatedAtUtc, loaded.CreatedAtUtc);
            Assert.Equal(_time.GetUtcNow().AddHours(1), loaded.UpdatedAtUtc);

            Assert.True((await repo.DeleteAsync(original.Id, Ct)).IsSuccess);
            Assert.Equal(ErrorCategory.NotFound, (await repo.DeleteAsync(original.Id, Ct)).Error!.Category);
            Assert.Equal(ErrorCategory.NotFound, (await repo.UpdateAsync(loaded, Ct)).Error!.Category);
            Assert.Empty((await repo.ListAsync(Ct)).Value);
        }
    }

    [Fact]
    public async Task Repository_UnknownProfile_IsNotFound()
    {
        using var services = BuildServices();
        await InitializeAsync(services);
        await using var scope = services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>()
            .GetAsync(ConnectionId.New(), Ct);

        Assert.Equal(ErrorCategory.NotFound, result.Error!.Category);
    }

    [Fact]
    public async Task Repository_DuplicateId_IsLocalStorageFailure()
    {
        using var services = BuildServices();
        await InitializeAsync(services);
        var profile = NewProfile();

        await using var scope = services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        await repo.AddAsync(profile, Ct);
        await using var other = services.CreateAsyncScope();
        var result = await other.ServiceProvider.GetRequiredService<IConnectionProfileRepository>().AddAsync(profile, Ct);

        Assert.Equal(ErrorCategory.LocalStorage, result.Error!.Category);
    }

    [Fact]
    public async Task Database_StoresNoSecretValues()
    {
        using var services = BuildServices();
        await InitializeAsync(services);
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>()
                .AddAsync(NewProfile(secret: new SecretReference("os", "opaque-key")), Ct);
        }

        await using var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM pragma_table_info('connection_profiles')";
        var columns = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                columns.Add(reader.GetString(0));
            }
        }

        Assert.DoesNotContain(columns, c => c.Contains("password", StringComparison.OrdinalIgnoreCase)
            || c.Contains("token", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("secret_key", columns);
    }

    [Fact]
    public async Task Initialize_BacksUpExistingDatabaseBeforeMigrating()
    {
        Directory.CreateDirectory(_directory);
        await using (var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE legacy_notes (id INTEGER PRIMARY KEY, body TEXT); INSERT INTO legacy_notes (body) VALUES ('keep me');";
            await command.ExecuteNonQueryAsync(Ct);
        }

        using var services = BuildServices();
        Assert.True((await InitializeAsync(services)).IsSuccess);

        var backup = Assert.Single(Directory.GetFiles(_directory, "*.bak"));
        Assert.EndsWith("mda.db.20261219T153000Z.bak", backup, StringComparison.Ordinal);
        await using var check = new SqliteConnection($"Data Source={backup};Mode=ReadOnly;Pooling=False");
        await check.OpenAsync(Ct);
        await using var query = check.CreateCommand();
        query.CommandText = "SELECT body FROM legacy_notes";
        Assert.Equal("keep me", await query.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task Initialize_FailureIsReportedAndNothingIsDeleted()
    {
        // A directory where the database file should be makes SQLite fail to open it.
        Directory.CreateDirectory(DatabasePath);
        File.WriteAllText(Path.Combine(DatabasePath, "marker.txt"), "x");
        using var services = BuildServices();

        var result = await InitializeAsync(services);

        Assert.Equal("storage.migration_failed", result.Error!.Code);
        Assert.Equal(ErrorCategory.LocalStorage, result.Error.Category);
        Assert.True(File.Exists(Path.Combine(DatabasePath, "marker.txt")));
    }
}
