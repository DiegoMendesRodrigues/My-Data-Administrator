using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Compare;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Model;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Transfer;

namespace MyDataAdministrator.UI.Tests;

/// <summary>A closed session leaves nothing behind, and an answer that arrives late does not replace a newer one.</summary>
public sealed class WorkspaceLifetimeTests
{
    private static async Task<(ShellViewModel Shell, WorkspaceHost Host)> OpenTwoAsync(FakeBackend backend)
    {
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas"));
        backend.Connections.Add(ShellAndPagesTests.Dto("Estoque"));
        var (shell, connections, host) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[1].OpenCommand.ExecuteAsync(null);
        Assert.Equal(2, host.Workspaces.Count);
        return (shell, host);
    }

    [Fact]
    public async Task ClosingASession_RemovesItFromTheHistory_EvenWhenVisitedManyTimes()
    {
        var (shell, host) = await OpenTwoAsync(new FakeBackend());
        var closing = host.Workspaces[1];
        shell.CurrentPage = shell.Pages[0];
        shell.CurrentPage = closing;
        shell.CurrentPage = shell.Pages[0];
        shell.CurrentPage = closing;

        host.Close(closing);

        Assert.DoesNotContain(closing, shell.OpenTabs);
        while (shell.CanGoBack)
        {
            shell.BackCommand.Execute(null);
            Assert.NotSame(closing, shell.CurrentPage);
        }

        while (shell.CanGoForward)
        {
            shell.ForwardCommand.Execute(null);
            Assert.NotSame(closing, shell.CurrentPage);
        }
    }

    [Fact]
    public async Task ClosingASession_IsForgottenByEveryPage_AndThePageTakesAnOpenOne()
    {
        var (shell, host) = await OpenTwoAsync(new FakeBackend());
        foreach (var page in shell.Pages)
        {
            await page.OnNavigatedToAsync();
        }

        var closing = host.Workspaces[0];
        var other = host.Workspaces[1];
        Assert.Same(closing, shell.Pages.OfType<MonitorViewModel>().Single().Connection);

        host.Close(closing);

        var remembered = new[]
        {
            shell.Pages.OfType<MonitorViewModel>().Single().Connection,
            shell.Pages.OfType<MetricsViewModel>().Single().Connection,
            shell.Pages.OfType<QueriesViewModel>().Single().Connection,
            shell.Pages.OfType<AlertsViewModel>().Single().Connection,
            shell.Pages.OfType<BackupViewModel>().Single().Connection,
            shell.Pages.OfType<ModelViewModel>().Single().SelectedConnection,
            shell.Pages.OfType<TransferViewModel>().Single().SourceConnection,
        };
        Assert.All(remembered, Assert.Null);
        Assert.Same(other, shell.Pages.OfType<TransferViewModel>().Single().TargetConnection);
        Assert.DoesNotContain(shell.Pages.OfType<CompareViewModel>().Single().Sources, s => s.Workspace == closing);

        var monitor = shell.Pages.OfType<MonitorViewModel>().Single();
        await monitor.OnNavigatedToAsync();
        Assert.Same(other, monitor.Connection);
    }

    [Fact]
    public async Task AFiringAlert_IsShownOnTheAlertsPage_EvenWithoutASession()
    {
        var backend = new FakeBackend { RulesAreFiring = true };
        backend.CreatedRules.Add(new(Guid.NewGuid(), "connections", "gt", 1, 0));
        var page = new AlertsViewModel(new FakeRunner(backend), new WorkspaceHost());

        await page.OnNavigatedToAsync();

        Assert.True(page.HasFiring);
        var row = Assert.Single(page.Firing);

        await page.DismissCommand.ExecuteAsync(row.RuleId);

        Assert.Equal([row.RuleId], backend.DismissedRules);
    }

    [Fact]
    public async Task TheAlertHistory_IsShownFiftyAtATime()
    {
        var backend = new FakeBackend();
        backend.AlertEvents.AddRange(Enumerable.Range(0, 120).Select(i =>
            new Application.Contracts.Monitoring.AlertEventDto(Guid.NewGuid(), Guid.NewGuid(), "connections", "resolved", i, DateTimeOffset.UnixEpoch)));
        var page = new AlertsViewModel(new FakeRunner(backend), new WorkspaceHost());

        await page.OnNavigatedToAsync();

        Assert.Equal(3, page.PageCount);
        Assert.Equal(50, page.Events.Count);
        page.GoToPageCommand.Execute(3);
        Assert.Equal(20, page.Events.Count);
    }

    [Fact]
    public async Task ClosingTheTabOfASession_KeepsItConnected_AndItComesBackWhenActivated()
    {
        var (shell, host) = await OpenTwoAsync(new FakeBackend());
        var workspace = host.Workspaces[1];

        shell.CloseTabCommand.Execute(workspace);

        Assert.DoesNotContain(workspace, shell.OpenTabs);
        Assert.Contains(workspace, host.Workspaces);
        Assert.Contains(workspace, shell.NavigationItems);
        host.Activate(workspace);
        Assert.Same(workspace, shell.CurrentPage);
        Assert.Contains(workspace, shell.OpenTabs);
    }

    [Fact]
    public async Task ComparingFromTheMenu_FillsTheDesiredSide_ThenTheCurrentOne()
    {
        var (shell, host) = await OpenTwoAsync(new FakeBackend());
        var compare = shell.Pages.OfType<CompareViewModel>().Single();

        await shell.ShowCompareAsync(host.Workspaces[0]);
        await shell.ShowCompareAsync(host.Workspaces[1]);

        Assert.Same(host.Workspaces[0], compare.Desired!.Workspace);
        Assert.Same(host.Workspaces[1], compare.Current!.Workspace);
    }

    [Fact]
    public async Task ClosingASession_ForgetsTheTableCopiedFromIt_AndOnlyThatOne()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [FakeBackend.Object("table/customers", "customers", Domain.Databases.DatabaseObjectKind.Table)];
        var (shell, host) = await OpenTwoAsync(backend);
        var (closing, other) = (host.Workspaces[0], host.Workspaces[1]);
        await closing.OnNavigatedToAsync();
        shell.Explorer.CopiedTable = closing.Objects[0];

        host.Close(other);
        Assert.NotNull(shell.Explorer.CopiedTable);

        host.Close(closing);
        Assert.Null(shell.Explorer.CopiedTable);
    }

    [Fact]
    public async Task Alerts_TwoRefreshesAtOnce_ListEachRuleOnce()
    {
        var backend = new FakeBackend();
        var (shell, host) = await OpenTwoAsync(backend);
        var runner = new GatedRunner(backend);
        var page = new AlertsViewModel(runner, host);
        page.Connection = host.Workspaces[0];
        await page.OnNavigatedToAsync();
        page.ThresholdText = "1";
        await page.AddCommand.ExecuteAsync(null);
        Assert.All(backend.EventQueries, Assert.Null); // the history is of every connection, even with one chosen
        var expected = page.Rules.Count;
        Assert.True(expected > 0);

        var gate = runner.Hold();
        var first = page.OnNavigatedToAsync();
        var second = page.OnNavigatedToAsync();
        gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(expected, page.Rules.Count);
        Assert.NotNull(shell);
    }

    [Fact]
    public async Task Transfer_TablesOfTheConnectionLeftBehind_AreNotListed()
    {
        var backend = new FakeBackend();
        var (_, host) = await OpenTwoAsync(backend);
        var runner = new GatedRunner(backend);
        var page = new TransferViewModel(runner, host);

        var gate = runner.Hold();
        page.SourceConnection = host.Workspaces[0];
        runner.Release();
        page.SourceConnection = host.Workspaces[1];
        await Wait.ForAsync(() => page.SourceTables.Count > 0);
        gate.SetResult();
        await runner.WhenHeldEndsAsync();

        Assert.Equal("t-" + host.Workspaces[1].Session.SessionId.Value, Assert.Single(page.SourceTables).Label);
    }

    [Fact]
    public async Task Transfer_TheAnalysisCanBeCancelled()
    {
        var backend = new FakeBackend();
        var (_, host) = await OpenTwoAsync(backend);
        var page = new TransferViewModel(new FakeRunner(backend), host)
        {
            SourceConnection = host.Workspaces[0],
            TargetConnection = host.Workspaces[1],
        };
        await Wait.ForAsync(() => page.SourceTables.Count > 0 && page.TargetTables.Count > 0);
        page.SourceTable = page.SourceTables[0];
        page.TargetTable = page.TargetTables[0];
        backend.OnTransfer = async token =>
        {
            await Task.Delay(Timeout.Infinite, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            return MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Contracts.Transfer.TransferReportDto>.Cancelled();
        };

        var analysing = page.AnalyzeCommand.ExecuteAsync(null);

        Assert.True(page.Operation.CancelCommand.CanExecute(null));
        page.Operation.CancelCommand.Execute(null);
        await analysing;
        Assert.False(page.IsBusy);
        Assert.False(page.StatusIsError);
        Assert.False(page.HasPendingConfirmation);
    }

    [Fact]
    public async Task UseCases_RunOutsideTheCallingThread()
    {
        var runner = new ScopedUseCaseRunner(new ProbeScopes());
        using var release = new ManualResetEventSlim();

        // The action blocks, as the SQLite provider does: in place, RunAsync would never return to release it.
        var running = runner.RunAsync<Probe, bool>(_ => Task.FromResult(release.Wait(TimeSpan.FromSeconds(10))));
        release.Set();

        Assert.True(await running);
    }

    private sealed class Probe;

    private sealed class ProbeScopes : IServiceScopeFactory, IServiceScope, IServiceProvider
    {
        public IServiceProvider ServiceProvider => this;

        public IServiceScope CreateScope() => this;

        public object GetService(Type serviceType) => new Probe();

        public void Dispose()
        {
        }
    }

    /// <summary>A runner whose answers can be held back.</summary>
    private sealed class GatedRunner(FakeBackend backend) : IUseCaseRunner
    {
        private readonly List<Task> _held = [];
        private TaskCompletionSource? _gate;

        public TaskCompletionSource Hold() => _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The next answers come at once; the ones already held keep waiting.</summary>
        public void Release() => _gate = null;

        public async Task WhenHeldEndsAsync()
        {
            await Task.WhenAll(_held);
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        public Task<TResult> RunAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action)
            where TUseCase : notnull
        {
            var task = Core(action, _gate);
            _held.Add(task);
            return task;
        }

        private async Task<TResult> Core<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action, TaskCompletionSource? gate)
            where TUseCase : notnull
        {
            if (gate is not null)
            {
                await gate.Task;
            }

            return await action((TUseCase)(object)backend);
        }
    }
}
