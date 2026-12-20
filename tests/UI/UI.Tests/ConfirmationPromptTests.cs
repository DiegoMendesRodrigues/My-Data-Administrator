using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The question before a risky command runs (RF-MDA-014, RNF-MDA-010, ADR-MDA-015).</summary>
public sealed class ConfirmationPromptTests
{
    private static ConfirmationRequestDto Needed(bool production, string? target = "ORDERS", bool destructive = true) =>
        new("tok-1", target, "SchemaChange", destructive, Production: production, DateTimeOffset.UtcNow.AddMinutes(2));

    private static QueryExecutionSummaryDto Asking(ConfirmationRequestDto confirmation) =>
        new(Guid.NewGuid(), false, 0, null, "query.confirmation_required", "needs confirmation", [], [], confirmation);

    private static async Task<(SessionWorkspaceViewModel Workspace, FakeBackend Backend, List<QueryExecutionRequest> Seen)> OpenAsync(
        ConfirmationRequestDto first)
    {
        var seen = new List<QueryExecutionRequest>();
        var backend = new FakeBackend
        {
            Execute = (request, _) =>
            {
                seen.Add(request);
                return Task.FromResult(request.ConfirmationToken is null
                    ? Result<QueryExecutionSummaryDto>.Success(Asking(first))
                    : Result<QueryExecutionSummaryDto>.Success(FakeBackend.Summary()));
            },
        };
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas"));
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        await shell.LastNavigation;
        return (workspace, backend, seen);
    }

    [Fact]
    public async Task ConfirmationNeeded_ShowsThePrompt_AndNothingRunsYet()
    {
        var (workspace, _, seen) = await OpenAsync(Needed(production: false));
        workspace.Document.SetText("drop table orders");

        await workspace.ExecuteCommand.ExecuteAsync(null);

        var prompt = Assert.IsType<ConfirmationPromptViewModel>(workspace.ActiveTab.Confirmation);
        Assert.Contains("ORDERS", prompt.Message, StringComparison.Ordinal);
        Assert.Single(seen);
        Assert.Empty(workspace.Results);
        Assert.False(workspace.ActiveTab.StatusIsError);
    }

    [Fact]
    public async Task Confirm_ResendsTheSameTextWithTheToken()
    {
        var (workspace, _, seen) = await OpenAsync(Needed(production: false));
        workspace.Document.SetText("drop table orders");
        await workspace.ExecuteCommand.ExecuteAsync(null);

        await workspace.ActiveTab.ConfirmRunCommand.ExecuteAsync(null);

        Assert.Equal(2, seen.Count);
        Assert.Equal(seen[0].Sql, seen[1].Sql);
        Assert.Equal(seen[0].Mode, seen[1].Mode);
        Assert.Equal("tok-1", seen[1].ConfirmationToken);
        Assert.Null(workspace.ActiveTab.Confirmation);
        Assert.False(workspace.ActiveTab.StatusIsError);
    }

    [Fact]
    public async Task ProductionPrompt_SaysSo_AndHasNoPhraseToType()
    {
        var (workspace, _, seen) = await OpenAsync(Needed(production: true));
        workspace.Document.SetText("drop table orders");
        await workspace.ExecuteCommand.ExecuteAsync(null);
        var prompt = workspace.ActiveTab.Confirmation!;

        Assert.Contains(MyDataAdministrator.Presentation.Resources.Strings.ConfirmProduction, prompt.Message, StringComparison.Ordinal);
        Assert.Contains("ORDERS", prompt.Message, StringComparison.Ordinal);
        await workspace.ActiveTab.ConfirmRunCommand.ExecuteAsync(null);

        Assert.Equal(2, seen.Count);
        Assert.Equal("tok-1", seen[1].ConfirmationToken);
    }

    [Fact]
    public async Task Cancel_SendsNothingMoreAndSaysSo()
    {
        var (workspace, _, seen) = await OpenAsync(Needed(production: true));
        workspace.Document.SetText("drop table orders");
        await workspace.ExecuteCommand.ExecuteAsync(null);

        workspace.ActiveTab.CancelConfirmationCommand.Execute(null);

        Assert.Null(workspace.ActiveTab.Confirmation);
        Assert.Single(seen);
        Assert.NotNull(workspace.ActiveTab.Status);
    }

    [Fact]
    public async Task EditingAfterTheQuestion_StartsFromScratch()
    {
        var (workspace, _, seen) = await OpenAsync(Needed(production: false));
        workspace.Document.SetText("drop table orders");
        await workspace.ExecuteCommand.ExecuteAsync(null);

        workspace.Document.SetText("drop table customers");
        await workspace.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(2, seen.Count);
        Assert.Null(seen[1].ConfirmationToken);
        Assert.Equal("drop table customers", seen[1].Sql);
    }
}
