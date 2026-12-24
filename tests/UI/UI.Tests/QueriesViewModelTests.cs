using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The Queries page: costly statements, plan and indexes (RF-MDA-052).</summary>
public sealed class QueriesViewModelTests
{
    private static async Task<(FakeBackend Backend, QueriesViewModel Page)> OpenAsync()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas", false));
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        var page = shell.Pages.OfType<QueriesViewModel>().Single();
        await page.OnNavigatedToAsync();
        return (backend, page);
    }

    [Fact]
    public async Task Load_ListsTopQueriesAndIndexFindings_WithTheCumulativeNote()
    {
        var (_, page) = await OpenAsync();

        await page.LoadCommand.ExecuteAsync(null);

        Assert.Equal("select 1", Assert.Single(page.TopQueries).Text);
        Assert.Equal("public.ix_a", Assert.Single(page.IndexFindings).Text);
        Assert.NotEmpty(page.Status!);
    }

    [Fact]
    public async Task Explain_SendsTheTextAndShowsThePlanLines()
    {
        var (backend, page) = await OpenAsync();
        page.Statement = "select * from t";

        await page.ExplainCommand.ExecuteAsync(null);

        Assert.Equal(["select * from t"], backend.Explained);
        Assert.Equal("Seq Scan · t", Assert.Single(page.Plan!.Roots).Title);
        Assert.Equal("raw plan", page.Plan.Raw);
    }

    [Fact]
    public async Task WithoutAConnection_SaysSo_AndCannotRun()
    {
        var backend = new FakeBackend();
        var (shell, _, _) = ShellAndPagesTests.Build(backend);
        var page = shell.Pages.OfType<QueriesViewModel>().Single();

        await page.OnNavigatedToAsync();

        Assert.NotEmpty(page.Status!);
        Assert.False(page.LoadCommand.CanExecute(null));
    }
}
