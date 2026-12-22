using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The Monitoring page: charts, formatting and the reason when there is nothing (RF-MDA-051).</summary>
public sealed class MetricsViewModelTests
{
    private static async Task<(FakeBackend Backend, MetricsViewModel Page)> OpenAsync(bool withConnection = true)
    {
        var backend = new FakeBackend();
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas", false));
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        if (withConnection)
        {
            shell.CurrentPage = connections;
            await shell.LastNavigation;
            await connections.Connections[0].OpenCommand.ExecuteAsync(null);
            Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        }

        var page = shell.Pages.OfType<MetricsViewModel>().Single();
        await page.OnNavigatedToAsync();
        return (backend, page);
    }

    [Fact]
    public async Task Page_ShowsOneCardPerSeries_WithLatestValueAndHowItWasMeasured()
    {
        var (_, page) = await OpenAsync();

        var card = Assert.Single(page.Cards);
        Assert.Equal(2, card.Points.Count);
        Assert.NotEmpty(card.LatestText);
        Assert.False(page.HasEmptyText);
    }

    [Fact]
    public async Task WithoutAConnection_SaysWhy()
    {
        var (_, page) = await OpenAsync(withConnection: false);

        Assert.Empty(page.Cards);
        Assert.True(page.HasEmptyText);
    }

    [Fact]
    public async Task NoSamples_ExplainsTheCollectionInterval_AndCollectNowAsksTheUseCase()
    {
        var (backend, page) = await OpenAsync();
        backend.MetricsReport = new MetricsReportDto([], "server", "no_samples", 30);

        await page.CollectNowCommand.ExecuteAsync(null);

        Assert.Equal(1, backend.MetricsCollected);
        Assert.Empty(page.Cards);
        Assert.Contains("30", page.EmptyText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2048, "bytes", "2.0 KiB")]
    [InlineData(1_073_741_824, "bytes", "1.0 GiB")]
    [InlineData(98.25, "percent", "98.3 %")]
    public void Format_UsesTheUnit(double value, string unit, string expected)
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            Assert.Equal(expected, MetricsViewModel.Format(value, unit));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }
}
