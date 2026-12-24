using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Domain.Queries;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;

namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>Code templates of the user in the local database (RF-MDA-021).</summary>
public sealed class SqlSnippetPersistenceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-tests", Guid.NewGuid().ToString("N"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task SavesReplacesAndDeletesATemplate()
    {
        await using var services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton(TimeProvider.System)
            .AddMdaPersistence(new LocalStorageOptions(Path.Combine(_directory, "mda.db")))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = services.CreateAsyncScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct)).IsSuccess);
        var repository = scope.ServiceProvider.GetRequiredService<ISqlSnippetRepository>();
        var snippet = new UserSnippet(Guid.NewGuid(), "vendas", "Vendas do dia", "SELECT *\nFROM ${tabela};", null, true);

        Assert.True((await repository.SaveAsync(snippet, Ct)).IsSuccess);
        Assert.Equal(snippet, Assert.Single((await repository.ListAsync(Ct)).Value));

        var changed = snippet with { Dialect = "tsql", Enabled = false };
        Assert.True((await repository.SaveAsync(changed, Ct)).IsSuccess);
        Assert.Equal(changed, Assert.Single((await repository.ListAsync(Ct)).Value));

        Assert.True((await repository.DeleteAsync(snippet.Id, Ct)).IsSuccess);
        Assert.Empty((await repository.ListAsync(Ct)).Value);
    }
}
