using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>The encrypted local database (ADR-MDA-053).</summary>
public sealed class LocalDatabaseProtectionTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("mda-protection").FullName;
    private readonly FakeSecretStore _secrets = new();

    private string DatabasePath => Path.Combine(_directory, "mda.db");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task NewDatabase_IsCreatedEncrypted_AndOpensAgain()
    {
        Assert.True((await StartAsync()).IsSuccess);
        Assert.False(LocalDatabaseProtection.IsPlain(DatabasePath));
        Assert.True((await StartAsync()).IsSuccess);
        Assert.DoesNotContain(_secrets.Secrets.Values.Single(), File.ReadAllText(DatabasePath + ".keyref"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlainDatabase_IsEncrypted_KeepsItsRows_AndLeavesNoCopyInClear()
    {
        await CreatePlainAsync();
        File.Copy(DatabasePath, DatabasePath + ".20260101T000000Z.bak");

        Assert.True((await StartAsync()).IsSuccess);

        Assert.False(LocalDatabaseProtection.IsPlain(DatabasePath));
        Assert.Equal("guardado", ReadRow());
        Assert.DoesNotContain(Directory.GetFiles(_directory), file => file.Contains(".plain-", StringComparison.Ordinal));
        Assert.DoesNotContain(Directory.GetFiles(_directory), file => file.EndsWith(".bak", StringComparison.Ordinal));
        Assert.False(File.Exists(DatabasePath + ".encrypting"));
    }

    [Fact]
    public async Task WithoutSecretStore_TheDatabaseStaysInClear_AndSaysSo()
    {
        await CreatePlainAsync();
        _secrets.Unavailable = true;
        var key = new LocalDatabaseKey();

        Assert.True((await StartAsync(key)).IsSuccess);

        Assert.True(key.IsUnprotected);
        Assert.True(LocalDatabaseProtection.IsPlain(DatabasePath));
        Assert.False(File.Exists(DatabasePath + ".keyref"));
    }

    [Fact]
    public async Task InterruptedBetweenTheTwoRenames_TheOriginalComesBack()
    {
        await CreatePlainAsync();
        File.Move(DatabasePath, DatabasePath + ".plain-20260101T000000000Z");
        File.WriteAllText(DatabasePath + ".encrypting", "incompleto");

        Assert.True((await StartAsync()).IsSuccess);

        Assert.Equal("guardado", ReadRow());
    }

    [Fact]
    public async Task LostKey_StopsTheStart_AndOnlySetAsideMovesTheDatabase()
    {
        Assert.True((await StartAsync()).IsSuccess);
        var before = File.ReadAllBytes(DatabasePath);
        _secrets.Secrets.Clear();

        var result = await StartAsync();

        Assert.Equal(LocalDatabaseProtection.KeyMissingCode, result.Error!.Code);
        Assert.Equal(before, File.ReadAllBytes(DatabasePath));

        using var provider = Provider(new LocalDatabaseKey());
        provider.GetRequiredService<LocalDatabaseProtection>().SetAside();
        Assert.False(File.Exists(DatabasePath));
        Assert.Contains(Directory.GetFiles(_directory), file => file.Contains(".locked-", StringComparison.Ordinal));
        Assert.True((await StartAsync()).IsSuccess);
    }

    [Fact]
    public async Task EncryptedDatabase_WithTheSecretStoreDown_IsNotTouched()
    {
        Assert.True((await StartAsync()).IsSuccess);
        _secrets.Unavailable = true;

        var result = await StartAsync();

        Assert.Equal("storage.key_unavailable", result.Error!.Code);
        Assert.False(LocalDatabaseProtection.IsPlain(DatabasePath));
    }

    private ServiceProvider Provider(LocalDatabaseKey key)
    {
        var services = new ServiceCollection()
            .AddSingleton(key)
            .AddSingleton<ISecretStore>(_secrets)
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddMdaPersistence(new LocalStorageOptions(DatabasePath))
            .AddSingleton<LocalDatabaseProtection>();
        return services.BuildServiceProvider();
    }

    private async Task<Result<Unit>> StartAsync(LocalDatabaseKey? key = null)
    {
        await using var provider = Provider(key ?? new LocalDatabaseKey());
        var protection = await provider.GetRequiredService<LocalDatabaseProtection>().PrepareAsync(Cancel);
        if (protection.IsFailure)
        {
            return protection;
        }

        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Cancel);
    }

    // The database of the previous versions: in clear, migrated, with a row of the user.
    private async Task CreatePlainAsync()
    {
        _secrets.Unavailable = true;
        Assert.True((await StartAsync()).IsSuccess);
        _secrets.Unavailable = false;
        using var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE probe(name TEXT); INSERT INTO probe VALUES ('guardado')";
        command.ExecuteNonQuery();
    }

    private string ReadRow()
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Password = _secrets.Secrets.Values.Single(),
            Pooling = false,
        };
        using var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM probe";
        return (string)command.ExecuteScalar()!;
    }

    private sealed class FakeSecretStore : ISecretStore
    {
        public Dictionary<string, string> Secrets { get; } = [];

        public bool Unavailable { get; set; }

        public Task<Result<SecretReference>> StoreAsync(ReadOnlyMemory<char> secret, CancellationToken cancellationToken)
        {
            if (Unavailable)
            {
                return Task.FromResult<Result<SecretReference>>(SecretStoreErrors.Unavailable("test"));
            }

            var reference = new SecretReference("fake", SecretKeys.New());
            Secrets[reference.Key] = secret.ToString();
            return Task.FromResult<Result<SecretReference>>(reference);
        }

        public Task<Result<SecretLease>> AcquireAsync(SecretReference reference, CancellationToken cancellationToken) =>
            Task.FromResult<Result<SecretLease>>(
                Unavailable ? SecretStoreErrors.Unavailable("test")
                : Secrets.TryGetValue(reference.Key, out var secret) ? new SecretLease(secret.ToCharArray())
                : SecretStoreErrors.NotFound);

        public Task<Result<Unit>> DeleteAsync(SecretReference reference, CancellationToken cancellationToken)
        {
            Secrets.Remove(reference.Key);
            return Task.FromResult(Result.Success());
        }
    }
}
