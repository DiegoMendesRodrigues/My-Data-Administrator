using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Domain.Queries;

namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>Code templates of the user in the local database (RF-MDA-021).</summary>
public sealed class SqlSnippetPersistenceTests() : LocalDatabaseTestBase(22)
{
    [Fact]
    public async Task SavesReplacesAndDeletesATemplate()
    {
        await using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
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
