using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The assistant panel (RF-MDA-060/061, CA-MDA-014, ADR-MDA-050).</summary>
public sealed class AiAssistantViewModelTests
{
    private static async Task<(SessionWorkspaceViewModel Workspace, FakeBackend Backend)> OpenAsync()
    {
        var backend = new FakeBackend { AiSettings = new AiSettingsDto(true, false, 24000) };
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas"));
        backend.AiProviders.Add(new AiProviderDto(Guid.NewGuid(), AiProviderKinds.Ollama, "Local", "http://localhost:11434/", "m", false, false));
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        await shell.LastNavigation;
        await workspace.Assistant.ToggleCommand.ExecuteAsync(null);
        return (workspace, backend);
    }

    [Fact]
    public async Task SendingNeedsAPreviewAndChangingTheRequestDropsIt()
    {
        var (workspace, backend) = await OpenAsync();
        var assistant = workspace.Assistant;
        workspace.Document.SetText("select 1");

        Assert.False(assistant.SendCommand.CanExecute(null));
        await assistant.PrepareCommand.ExecuteAsync(null);
        Assert.True(assistant.SendCommand.CanExecute(null));
        assistant.Instruction = "other";

        Assert.False(assistant.HasPreview);
        Assert.False(assistant.SendCommand.CanExecute(null));
        Assert.Equal("select 1", Assert.Single(backend.AiPrepared).Query);
        Assert.Empty(backend.AiSent);
    }

    [Fact]
    public async Task ARemoteProviderIsAuthorizedBeforeSending()
    {
        var (workspace, backend) = await OpenAsync();
        backend.AiNeedsConsent = true;
        await workspace.Assistant.PrepareCommand.ExecuteAsync(null);

        Assert.False(workspace.Assistant.SendCommand.CanExecute(null));
        await workspace.Assistant.AuthorizeCommand.ExecuteAsync(null);

        Assert.True(workspace.Assistant.SendCommand.CanExecute(null));
    }

    [Fact]
    public async Task InsertingASuggestionOnlyWritesText()
    {
        var (workspace, backend) = await OpenAsync();
        backend.AiBlocks.Add(new AiCodeBlockDto("DROP TABLE t", AiRisks.Destructive));
        workspace.Document.SetText("select 1");
        await workspace.Assistant.PrepareCommand.ExecuteAsync(null);
        await workspace.Assistant.SendCommand.ExecuteAsync(null);
        var block = Assert.Single(workspace.Assistant.Blocks);

        workspace.Assistant.InsertCommand.Execute(block);

        Assert.True(block.HasBadge);
        Assert.EndsWith("DROP TABLE t", workspace.Document.GetText(), StringComparison.Ordinal);
        Assert.StartsWith("select 1", workspace.Document.GetText(), StringComparison.Ordinal);
        Assert.Equal(0, backend.Executions);
    }
}
