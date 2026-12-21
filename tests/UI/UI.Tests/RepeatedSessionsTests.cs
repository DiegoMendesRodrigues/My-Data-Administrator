using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.UI.Tests;

/// <summary>A connection that is already open shows its session instead of opening another; extra sessions are numbered.</summary>
public sealed class RepeatedSessionsTests
{
    [Fact]
    public async Task OpeningAnOpenConnection_ShowsTheExistingSession_AndNewSessionOpensAnotherNumbered()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(ShellAndPagesTests.Dto("Senhas"));
        var (shell, connections, workspaces) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        var item = connections.Connections[0];
        Assert.False(item.HasOpenSession);

        await item.OpenCommand.ExecuteAsync(null);
        Assert.True(item.HasOpenSession);
        Assert.Equal("Senhas", workspaces.Workspaces[0].Title);

        await item.OpenCommand.ExecuteAsync(null);
        Assert.Single(workspaces.Workspaces);
        Assert.Equal(Strings.ConnectionsAlreadyOpen, item.Status);
        Assert.False(item.StatusIsError);

        await item.OpenNewCommand.ExecuteAsync(null);
        Assert.Equal(["Senhas (1)", "Senhas (2)"], workspaces.Workspaces.Select(w => w.Title));

        workspaces.Close(workspaces.Workspaces[0]);
        Assert.Equal("Senhas", Assert.Single(workspaces.Workspaces).Title);
        Assert.True(item.HasOpenSession);

        workspaces.Close(workspaces.Workspaces[0]);
        Assert.False(item.HasOpenSession);
    }
}
