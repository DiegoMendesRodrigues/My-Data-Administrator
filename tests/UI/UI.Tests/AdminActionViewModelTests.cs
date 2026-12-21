using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>Administrative actions in the explorer: enabling, preview, confirmed run and refresh (RF-MDA-012 to 015, CA-MDA-007).</summary>
public sealed class AdminActionViewModelTests
{
    private static async Task<(FakeBackend Backend, SessionWorkspaceViewModel Workspace)> OpenAsync(bool readOnly = false)
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [FakeBackend.Object("schema/main", "main", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/main"] = [FakeBackend.Object("table/main/customers", "customers", DatabaseObjectKind.Table)];
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas", readOnly));
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        await shell.LastNavigation;
        workspace.Objects[0].IsExpanded = true;
        await workspace.Objects[0].Loading;
        return (backend, workspace);
    }

    [Fact]
    public async Task Actions_AreEnabledByTheKindOfNode_AndNeverOnAReadOnlyProfile()
    {
        var (_, workspace) = await OpenAsync();

        workspace.SelectedNode = workspace.Objects[0];
        Assert.True(workspace.CreateTableCommand.CanExecute(null));
        Assert.False(workspace.DropTableCommand.CanExecute(null));

        workspace.SelectedNode = workspace.Objects[0].Children[0];
        Assert.True(workspace.DropTableCommand.CanExecute(null));
        Assert.False(workspace.CreateTableCommand.CanExecute(null));

        var (_, readOnly) = await OpenAsync(readOnly: true);
        readOnly.SelectedNode = readOnly.Objects[0].Children[0];
        Assert.False(readOnly.DropTableCommand.CanExecute(null));
    }

    [Fact]
    public async Task Drop_ShowsTheScriptFirst_ThenRunsWithTheToken_AndRefreshesTheExplorer()
    {
        var (backend, workspace) = await OpenAsync();
        var confirmation = new ConfirmationRequestDto("tok", "main.customers", "SchemaChange", true, false, DateTimeOffset.UtcNow.AddMinutes(2));
        backend.AdminPreview = _ => new AdminPreviewDto("DROP TABLE \"main\".\"customers\"", "main.customers", true, false, false, [], confirmation);
        backend.AdminRun = _ => new AdminResultDto(true, null, null, null, null);
        workspace.SelectedNode = workspace.Objects[0].Children[0];

        await workspace.DropTableCommand.ExecuteAsync(null);
        var admin = workspace.Admin!;

        Assert.Equal("DROP TABLE \"main\".\"customers\"", admin.Script);
        Assert.NotNull(admin.Confirmation);
        Assert.Empty(backend.AdminRequests);

        backend.Metadata["schema/main"] = [];
        await admin.RunCommand.ExecuteAsync(null);

        Assert.Equal("tok", Assert.Single(backend.AdminRequests).ConfirmationToken);
        Assert.True(admin.IsDone);
        await workspace.Objects[0].Loading;
        Assert.Empty(workspace.Objects[0].Children);
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("dependency")]
    [InlineData("exists")]
    public async Task AServerRefusal_ShowsADistinctMessage_AndChangesNothing(string kind)
    {
        var (backend, workspace) = await OpenAsync();
        var confirmation = new ConfirmationRequestDto("tok", "main.customers", "SchemaChange", true, false, DateTimeOffset.UtcNow.AddMinutes(2));
        backend.AdminPreview = _ => new AdminPreviewDto("DROP TABLE x", "main.customers", true, false, false, [], confirmation);
        backend.AdminRun = _ => new AdminResultDto(false, "db.x", "SERVER-TEXT", kind, null);
        workspace.SelectedNode = workspace.Objects[0].Children[0];
        await workspace.DropTableCommand.ExecuteAsync(null);

        await workspace.Admin!.RunCommand.ExecuteAsync(null);

        Assert.False(workspace.Admin.IsDone);
        Assert.True(workspace.Admin.StatusIsError);
        Assert.Contains("SERVER-TEXT", workspace.Admin.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABlockedPreview_OffersNoConfirmation()
    {
        var (backend, workspace) = await OpenAsync();
        backend.AdminPreview = _ => new AdminPreviewDto("DROP TABLE x", "main.customers", true, false, true, [], null);
        workspace.SelectedNode = workspace.Objects[0].Children[0];

        await workspace.DropTableCommand.ExecuteAsync(null);

        Assert.Null(workspace.Admin!.Confirmation);
        Assert.True(workspace.Admin.StatusIsError);
    }
}
