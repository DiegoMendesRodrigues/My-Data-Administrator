using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The Alerts page: creating rules and the notice of firing alerts (RF-MDA-053).</summary>
public sealed class AlertsViewModelTests
{
    private static async Task<(FakeBackend Backend, AlertsViewModel Page)> OpenAsync()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas", false));
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        var page = shell.Pages.OfType<AlertsViewModel>().Single();
        await page.OnNavigatedToAsync();
        return (backend, page);
    }

    [Fact]
    public async Task Add_SendsTheRuleWithTheWindowInSeconds_AndListsIt()
    {
        var (backend, page) = await OpenAsync();
        page.ThresholdText = "100";
        page.WindowMinutesText = "5";

        await page.AddCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.CreatedRules);
        Assert.Equal(("connections", "gt", 100d, 300), (request.Metric, request.Comparator, request.Threshold, request.WindowSeconds));
        Assert.Single(page.Rules);
    }

    [Fact]
    public async Task Add_RefusesTextThatIsNotANumber()
    {
        var (backend, page) = await OpenAsync();
        page.ThresholdText = "muito";

        await page.AddCommand.ExecuteAsync(null);

        Assert.Empty(backend.CreatedRules);
        Assert.NotEmpty(page.Status!);
    }

    [Fact]
    public void StatusBar_ShowsTheNoticeOnlyWhileAlertsAreFiring()
    {
        var backend = new FakeBackend();
        var signal = new AlertSignal();
        var (shell, _, _) = ShellAndPagesTests.Build(backend, alertSignal: signal);

        shell.RefreshEditorStatus();
        Assert.False(shell.HasAlertNotice);

        signal.Set(2);
        shell.RefreshEditorStatus();
        Assert.True(shell.HasAlertNotice);
        Assert.Contains("2", shell.AlertNotice, StringComparison.Ordinal);
    }
}
