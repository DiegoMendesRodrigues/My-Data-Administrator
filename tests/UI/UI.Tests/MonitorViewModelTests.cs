using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The Sessions page: listing without the session that looks, and ending with confirmation (RF-MDA-050).</summary>
public sealed class MonitorViewModelTests
{
    private static async Task<(FakeBackend Backend, ShellViewModel Shell, MonitorViewModel Monitor)> OpenAsync()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas", false));
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        var monitor = shell.Pages.OfType<MonitorViewModel>().Single();
        await monitor.OnNavigatedToAsync();
        return (backend, shell, monitor);
    }

    [Fact]
    public async Task Page_ListsTheSessions_WithoutTheOneThatLooks_AndSaysTheSource()
    {
        var (_, _, monitor) = await OpenAsync();

        var shown = Assert.Single(monitor.Sessions);
        Assert.Equal("8", shown.Id);
        Assert.Contains("server", monitor.SourceText, StringComparison.Ordinal);
        Assert.True(monitor.NoLocks);
    }

    [Fact]
    public async Task Ending_AsksFirst_AndSendsTheTokenOnConfirm()
    {
        var (backend, _, monitor) = await OpenAsync();
        monitor.SelectedSession = monitor.Sessions[0];

        await monitor.EndCommand.ExecuteAsync(null);
        Assert.True(monitor.HasPendingEnd);
        Assert.Null(Assert.Single(backend.KillRequests).ConfirmationToken);

        await monitor.ConfirmEndCommand.ExecuteAsync(null);

        Assert.False(monitor.HasPendingEnd);
        Assert.Equal("tok", backend.KillRequests[^1].ConfirmationToken);
        Assert.False(monitor.StatusIsError);
    }

    [Fact]
    public async Task Keeping_DropsThePendingEnd()
    {
        var (backend, _, monitor) = await OpenAsync();
        monitor.SelectedSession = monitor.Sessions[0];
        await monitor.EndCommand.ExecuteAsync(null);

        monitor.KeepSessionCommand.Execute(null);

        Assert.False(monitor.HasPendingEnd);
        Assert.Single(backend.KillRequests);
    }
}
