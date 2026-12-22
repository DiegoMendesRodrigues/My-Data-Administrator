using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The Tasks page: creating tasks and the one-time confirmation of a backup task (RF-MDA-055).</summary>
public sealed class TasksViewModelTests
{
    private static async Task<(FakeBackend Backend, TasksViewModel Page)> OpenAsync()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas", false));
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        var page = shell.Pages.OfType<TasksViewModel>().Single();
        await page.OnNavigatedToAsync();
        return (backend, page);
    }

    [Fact]
    public async Task Create_SendsTheScheduleInSeconds_AndListsTheTask()
    {
        var (backend, page) = await OpenAsync();
        page.Name = "saude";
        page.Payload = "SELECT 1";
        page.IntervalMinutesText = "15";

        await page.CreateCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.TaskRequests);
        Assert.Equal(("query", "interval", 900), (request.Kind, request.ScheduleKind, request.IntervalSeconds));
        Assert.Single(page.Tasks);
    }

    [Fact]
    public async Task BackupTask_NeedsTheOneTimeConfirmation_BeforeItIsCreated()
    {
        var (backend, page) = await OpenAsync();
        page.Name = "noite";
        page.SelectedKind = page.Kinds[1];
        page.Payload = "/b/x.bak";

        await page.CreateCommand.ExecuteAsync(null);

        Assert.True(page.HasConfirmation);
        Assert.Empty(backend.TaskRequests);

        await page.ConfirmCommand.ExecuteAsync(null);

        Assert.False(page.HasConfirmation);
        Assert.Equal("tok", Assert.Single(backend.TaskRequests).ConfirmationToken);
    }

    [Fact]
    public async Task InvalidTime_IsRefusedBeforeAnyCall()
    {
        var (backend, page) = await OpenAsync();
        page.TimeText = "25:99";

        await page.CreateCommand.ExecuteAsync(null);

        Assert.Empty(backend.TaskRequests);
        Assert.NotEmpty(page.Status!);
    }
}
