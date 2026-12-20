using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;
using static MyDataAdministrator.UI.Tests.ShellAndPagesTests;

namespace MyDataAdministrator.UI.Tests;

/// <summary>Sprint 9: connection management (RF-MDA-001, RF-MDA-002) and explorer (RF-MDA-011).</summary>
public sealed class ConnectionManagementViewModelTests
{
    private static ConnectionProfileDto Pg(string name, string environment = "Production", string? group = null, bool secret = true) =>
        new(Guid.NewGuid(), name, "pg", environment, "UsernamePassword", "db:5432", "sales", "ana", false, true, 20, secret, group);

    [Fact]
    public async Task List_GroupsConnectionsUngroupedLastAndFilters()
    {
        var backend = new FakeBackend { Connections = [Pg("Sales", group: "Vendas"), Pg("Local", "Local"), Pg("Stock", "Staging", "Estoque")] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(["Estoque", "Vendas", Strings.ConnectionsUngrouped], connections.Groups.Select(g => g.Header));
        var sales = connections.Groups[1].Items.Single();
        Assert.True(sales.IsProduction);
        Assert.Equal(Strings.EnvironmentProduction, sales.EnvironmentLabel);
        Assert.True(connections.Groups[2].Items.Single().IsDevelopment);
        Assert.True(connections.Groups[0].Items.Single().IsStaging);

        connections.Filter = "estoq";
        Assert.Equal("Stock", connections.Groups.Single().Items.Single().Name);

        connections.Filter = "nothing-like-this";
        Assert.Empty(connections.Groups);
        Assert.True(connections.HasNoMatch);
    }

    [Fact]
    public async Task Edit_PrefillsFormLocksConnectorAndKeepsSecretWhenBlank()
    {
        var profile = Pg("Sales", group: "Vendas");
        var backend = new FakeBackend { Connections = [profile] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);

        await connections.Connections[0].EditCommand.ExecuteAsync(null);
        var editor = connections.Editor!;

        Assert.True(editor.IsEditMode);
        Assert.False(editor.CanChooseConnector);
        Assert.Equal(Strings.EditorEditTitle, editor.TitleText);
        Assert.Equal(("Sales", "pg", "Production", "UsernamePassword", "db:5432", "Vendas"),
            (editor.Name, editor.SelectedConnector!.Value, editor.SelectedEnvironment.Value, editor.SelectedAuthentication!.Value, editor.Endpoint, editor.Group));
        Assert.Equal(Strings.EditorKeepSecretHint, editor.SecretHintText);

        editor.Name = "Sales EU";
        editor.Group = "Europa";
        await editor.SaveCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.Updated);
        Assert.Equal((profile.Id, "Sales EU", "Europa", SecretUpdate.Keep, (string?)null), (request.Id, request.Name, request.Group, request.Secret, request.SecretValue));
        Assert.Null(connections.Editor);
        Assert.Equal("Europa", connections.Groups.Single().Header);
    }

    [Theory]
    [InlineData("new-pass", false, SecretUpdate.Replace)]
    [InlineData("", true, SecretUpdate.Clear)]
    public async Task Edit_ReplacesOrClearsTheSecret(string secret, bool clear, SecretUpdate expected)
    {
        var backend = new FakeBackend { Connections = [Pg("Sales")] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);
        await connections.Connections[0].EditCommand.ExecuteAsync(null);
        var editor = connections.Editor!;

        editor.Secret = secret;
        editor.ClearSecret = clear;
        await editor.SaveCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.Updated);
        Assert.Equal(expected, request.Secret);
        Assert.Equal(secret.Length > 0 ? secret : null, request.SecretValue);
        Assert.Equal(string.Empty, editor.Secret);
    }

    [Fact]
    public async Task Duplicate_UsesCopyNameAndRefreshes()
    {
        var backend = new FakeBackend { Connections = [Pg("Sales")] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);

        await connections.Connections[0].DuplicateCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Format(Strings.ConnectionsCopyName, "Sales"), Assert.Single(backend.Duplicated).Name);
        Assert.Equal(2, connections.Connections.Count);
    }

    [Fact]
    public async Task Delete_AsksForConfirmationNamingTheTarget()
    {
        var backend = new FakeBackend { Connections = [Pg("Sales")] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);
        var item = connections.Connections[0];

        item.DeleteCommand.Execute(null);
        Assert.True(item.IsConfirmingDelete);
        Assert.Empty(backend.Deleted);
        Assert.Contains("Sales", item.DeleteConfirmText, StringComparison.Ordinal);
        Assert.Contains(Strings.EnvironmentProduction, item.DeleteConfirmText, StringComparison.Ordinal);

        item.CancelDeleteCommand.Execute(null);
        Assert.False(item.IsConfirmingDelete);
        Assert.Empty(backend.Deleted);

        item.DeleteCommand.Execute(null);
        await item.ConfirmDeleteCommand.ExecuteAsync(null);
        Assert.Single(backend.Deleted);
        Assert.Empty(connections.Connections);
    }

    [Fact]
    public async Task Delete_FailureIsShownOnTheItem()
    {
        var backend = new FakeBackend { Connections = [Pg("Sales")], DeleteError = Error.Conflict("connection.in_use", "Close the sessions.") };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);
        var item = connections.Connections[0];

        item.DeleteCommand.Execute(null);
        await item.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.True(item.StatusIsError);
        Assert.Equal(Strings.Format(Strings.ConnectionsDeleteFailed, "Close the sessions."), item.Status);
        Assert.Single(connections.Connections);
    }

    private static async Task<SessionWorkspaceViewModel> WorkspaceAsync(FakeBackend backend)
    {
        backend.Connections.Add(Dto("Vendas"));
        var (shell, connections, _) = Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        await shell.LastNavigation;
        return workspace;
    }

    private static FakeBackend TreeBackend()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [FakeBackend.Object("schema/main", "main", DatabaseObjectKind.Schema), FakeBackend.Object("schema/audit", "audit", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/main"] = [FakeBackend.Object("table/main/customers", "customers", DatabaseObjectKind.Table), FakeBackend.Object("table/main/orders", "orders", DatabaseObjectKind.Table)];
        backend.Metadata["table/main/customers"] = [FakeBackend.Object("column/main/customers/id", "id", DatabaseObjectKind.Column, "INTEGER", pk: true)];
        return backend;
    }

    [Fact]
    public async Task Explorer_FilterShowsMatchesAndTheirAncestors()
    {
        var workspace = await WorkspaceAsync(TreeBackend());
        var main = workspace.Objects[0];
        main.IsExpanded = true;
        await main.Loading;

        workspace.ObjectFilter = "cust";

        Assert.True(main.IsVisible);
        Assert.False(workspace.Objects[1].IsVisible);
        Assert.Equal([true, false], main.Children.Select(c => c.IsVisible));

        workspace.ObjectFilter = "main";
        Assert.All(main.Children, c => Assert.True(c.IsVisible));

        workspace.ObjectFilter = string.Empty;
        Assert.All(workspace.Objects, o => Assert.True(o.IsVisible));
    }

    [Fact]
    public async Task Explorer_ShowsPropertiesAndDdlThatCanGoToTheEditor()
    {
        var workspace = await WorkspaceAsync(TreeBackend());
        var main = workspace.Objects[0];
        main.IsExpanded = true;
        await main.Loading;
        var customers = main.Children[0];
        customers.IsExpanded = true;
        await customers.Loading;

        Assert.False(workspace.ShowDdlCommand.CanExecute(null));
        workspace.SelectedNode = customers.Children[0];

        Assert.Contains(workspace.Properties, p => p.Name == Strings.PropertyDataType && p.Value == "INTEGER");
        Assert.Contains(workspace.Properties, p => p.Name == Strings.PropertyPrimaryKey && p.Value == Strings.PropertyYes);
        Assert.Contains(workspace.Properties, p => p.Name == Strings.PropertyId && p.Value == "column/main/customers/id");

        workspace.SelectedNode = customers;
        await workspace.ShowDdlCommand.ExecuteAsync(null);
        Assert.Equal("CREATE TABLE table/main/customers;", workspace.Ddl);

        workspace.CopyDdlToEditorCommand.Execute(null);
        Assert.Equal(workspace.Ddl, workspace.Document.GetText());

        workspace.SelectedNode = main;
        Assert.Null(workspace.Ddl);
    }

    [Fact]
    public async Task Explorer_DistinguishesUnsupportedDdlFromFailure()
    {
        var backend = TreeBackend();
        var workspace = await WorkspaceAsync(backend);
        workspace.SelectedNode = workspace.Objects[0];

        backend.CreateScript = _ => Error.Unsupported("capability.unsupported", "No.");
        await workspace.ShowDdlCommand.ExecuteAsync(null);
        Assert.Equal(Strings.WorkspaceDdlUnsupported, workspace.DdlMessage);

        backend.CreateScript = _ => Error.Forbidden("x.denied", "Permission denied.");
        await workspace.ShowDdlCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Format(Strings.WorkspaceDdlFailed, "Permission denied."), workspace.DdlMessage);
        Assert.Null(workspace.Ddl);
    }
}
