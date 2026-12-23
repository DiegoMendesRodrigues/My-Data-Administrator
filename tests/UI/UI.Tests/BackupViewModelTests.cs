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
        backend.Paths.Path = "/b/x.bak";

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
        backend.Paths.Path = "/b/x.bak";
        await page.BackupCommand.ExecuteAsync(null);

        page.CancelConfirmationCommand.Execute(null);

        Assert.False(page.HasConfirmation);
        Assert.Single(backend.BackupRequests);
    }

    [Fact]
    public async Task GivingUpTheDialog_AsksNothing()
    {
        var (backend, page) = await OpenAsync();

        await page.BackupCommand.ExecuteAsync(null);

        Assert.False(page.HasConfirmation);
        Assert.Empty(backend.BackupRequests);
    }

    [Fact]
    public async Task APathOnTheServer_IsTyped()
    {
        var (backend, page) = await OpenAsync();
        backend.BackupSupport = new(true, true, false, true, "sqlserver", "SQL Server", [], null);
        await page.OnNavigatedToAsync();

        Assert.True(page.TypesPath);
        Assert.False(page.BackupCommand.CanExecute(null));
    }

    [Fact]
    public async Task WithoutBackup_TheReasonIsShown_AndNothingCanRun()
    {
        var (backend, page) = await OpenAsync();
        backend.BackupSupport = new(false, false, false, false, "oracle", "Oracle", [], null);
        await page.OnNavigatedToAsync();

        Assert.Contains("Oracle", page.Unavailable, StringComparison.Ordinal);
        Assert.False(page.BackupCommand.CanExecute(null));
        Assert.False(page.RestoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task MissingProgram_BlocksTheBackup_AndTheFolderCanBeChosen()
    {
        var (backend, page) = await OpenAsync();
        backend.BackupSupport = new(true, false, false, false, "mongodb", "MongoDB", ["mongodump"], null);
        await page.OnNavigatedToAsync();

        Assert.True(page.ProgramMissing);
        Assert.False(page.BackupCommand.CanExecute(null));
        Assert.False(page.CanRestore);

        backend.Paths.Path = "/opt/tools";
        backend.BackupSupport = backend.BackupSupport with { ToolPath = "/opt/tools/mongodump" };
        await page.PickProgramsCommand.ExecuteAsync(null);

        Assert.Equal("/opt/tools", backend.ToolFolder);
        Assert.True(page.BackupCommand.CanExecute(null));
    }
}
