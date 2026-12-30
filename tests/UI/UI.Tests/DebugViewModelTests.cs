using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.UI.Tests;

public sealed class DebugViewModelTests
{
    private sealed class Debugger : IRoutineDebugUseCases
    {
        public Queue<DebugStop> Stops { get; } = new();

        public List<bool> Finished { get; } = [];

        public IReadOnlyList<int> Breakpoints { get; private set; } = [];

        public ConfirmationRequestDto? Confirmation { get; set; }

        public Task<Result<DebugRoutineDto>> InspectAsync(Guid sessionId, string objectId, CancellationToken cancellationToken) =>
            Task.FromResult<Result<DebugRoutineDto>>(new DebugRoutineDto("public.soma", "begin\n  x := 1;\nend", [2], [new DebugParameter("a", "integer", false)], false, ["nextval"]));

        public Task<Result<DebugStartDto>> StartAsync(DebugStartRequest request, CancellationToken cancellationToken) =>
            Task.FromResult<Result<DebugStartDto>>((request.ConfirmationToken is null && Confirmation is not null
                ? new DebugStartDto(null, Confirmation)
                : new DebugStartDto(Guid.NewGuid(), null)));

        public Task<Result<DebugStop>> ResumeAsync(Guid debugId, DebugCommand command, IReadOnlyCollection<int> breakpoints, CancellationToken cancellationToken)
        {
            Breakpoints = [.. breakpoints];
            return Task.FromResult<Result<DebugStop>>(Stops.Dequeue());
        }

        public void SetBreakpoints(Guid debugId, IReadOnlyCollection<int> lines) => Breakpoints = [.. lines];

        public void Pause(Guid debugId)
        {
        }

        public Task<Result<Unit>> FinishAsync(Guid debugId, bool commit, CancellationToken cancellationToken)
        {
            Finished.Add(commit);
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class Runner(Debugger debugger) : IUseCaseRunner
    {
        public Task<TResult> RunAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action)
            where TUseCase : notnull => action((TUseCase)(object)debugger);
    }

    private static async Task<(DebugViewModel Page, Debugger Debugger)> OpenAsync()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas", false));
        var (shell, connections, workspaces) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.Single(workspaces.Workspaces);
        var debugger = new Debugger();
        var page = new DebugViewModel(new Runner(debugger));
        await page.ShowAsync(workspace, "routine");
        return (page, debugger);
    }

    [Fact]
    public async Task ARoutineIsShownWithItsBreakableLinesParametersAndWarnings()
    {
        var (page, _) = await OpenAsync();

        Assert.Equal("public.soma", page.RoutineName);
        Assert.Equal([false, true, false], page.Lines.Select(l => l.CanBreak));
        Assert.Equal("a (integer)", Assert.Single(page.Arguments).Label);
        Assert.Contains("nextval", page.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SteppingShowsTheLineAndTheVariablesAndStoppingUndoes()
    {
        var (page, debugger) = await OpenAsync();
        debugger.Stops.Enqueue(new DebugStop(false, 2, """{"x":null,"a":7}""", []));
        page.Lines[1].IsBreakpoint = true;

        await page.StartStepCommand.ExecuteAsync(null);

        Assert.True(page.Lines[1].IsCurrent);
        Assert.Equal([2], debugger.Breakpoints);
        Assert.Equal([new DebugVariableRow("x", "NULL"), new DebugVariableRow("a", "7")], page.Variables);
        Assert.False(page.KeepCommand.CanExecute(null));

        await page.StopCommand.ExecuteAsync(null);

        Assert.Equal([false], debugger.Finished);
        Assert.Equal(Strings.DebugUndone, page.Status);
        Assert.False(page.IsDebugging);
    }

    [Fact]
    public async Task ChangesAreKeptOnlyAfterTheEndAndOnceConfirmed()
    {
        var (page, debugger) = await OpenAsync();
        debugger.Stops.Enqueue(new DebugStop(true, 0, null, ["7"]));
        await page.StartRunCommand.ExecuteAsync(null);

        page.KeepCommand.Execute(null);

        Assert.True(page.HasPendingConfirmation);
        Assert.Empty(debugger.Finished);

        await page.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal([true], debugger.Finished);
        Assert.Equal(["7"], page.Output);
    }

    [Fact]
    public async Task AProductionRoutineRunsOnlyAfterTheAnswer()
    {
        var (page, debugger) = await OpenAsync();
        debugger.Confirmation = new ConfirmationRequestDto("t", "public.soma", "Administrative", false, true, DateTimeOffset.MaxValue);
        debugger.Stops.Enqueue(new DebugStop(false, 2, null, []));

        await page.StartStepCommand.ExecuteAsync(null);

        Assert.True(page.HasPendingConfirmation);
        Assert.False(page.IsDebugging);

        await page.ConfirmCommand.ExecuteAsync(null);

        Assert.True(page.IsDebugging);
    }
}
