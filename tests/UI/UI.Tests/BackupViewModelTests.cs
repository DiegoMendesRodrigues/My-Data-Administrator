using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The Backup page: nothing runs before the confirmation (RF-MDA-054).</summary>
public sealed class BackupViewModelTests
{
    private static async Task<(FakeBackend Backend, BackupViewModel Page)> OpenAsync()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas", false));
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        var page = shell.Pages.OfType<BackupViewModel>().Single();
        await page.OnNavigatedToAsync();
        return (backend, page);
    }

    [Fact]
    public async Task Restore_ShowsTheStrongConfirmation_AndOnlyRunsAfterConfirm()
    {
        var (backend, page) = await OpenAsync();
        page.Path = "/b/x.bak";

        await page.RestoreCommand.ExecuteAsync(null);

        Assert.True(page.HasConfirmation);
        Assert.Contains("/b/x.bak", page.ConfirmationText, StringComparison.Ordinal);
        Assert.Null(Assert.Single(backend.BackupRequests).ConfirmationToken);

        await page.ConfirmCommand.ExecuteAsync(null);

        Assert.False(page.HasConfirmation);
        Assert.Equal("tok", backend.BackupRequests[^1].ConfirmationToken);
        Assert.NotEmpty(page.Status!);
    }

    [Fact]
    public async Task Cancel_DropsTheConfirmation_WithoutRunning()
    {
        var (backend, page) = await OpenAsync();
        page.Path = "/b/x.bak";
        await page.BackupCommand.ExecuteAsync(null);

        page.CancelConfirmationCommand.Execute(null);

        Assert.False(page.HasConfirmation);
        Assert.Single(backend.BackupRequests);
    }

    [Fact]
    public async Task WithoutAPath_NothingCanRun()
    {
        var (_, page) = await OpenAsync();

        Assert.False(page.BackupCommand.CanExecute(null));
        Assert.False(page.RestoreCommand.CanExecute(null));
    }
}
