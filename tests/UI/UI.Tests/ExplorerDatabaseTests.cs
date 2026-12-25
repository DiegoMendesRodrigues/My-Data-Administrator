using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.ViewModels;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The "Bancos de dados" level: each other database of the server opens in a session of its own (ADR-MDA-072).</summary>
public sealed class ExplorerDatabaseTests
{
    private static async Task<(ShellViewModel Shell, ConnectionNodeViewModel Node, CatalogFolderViewModel Folder)> OpenAsync(FakeBackend backend)
    {
        backend.Connections.Add(ShellAndPagesTests.Dto("Banco"));
        backend.Connectors =
        [
            new ConnectorDto("sqlite", "SQLite", "Relational", ["None"], HasSchemas: true,
                CatalogFolders: [new CatalogFolder(CatalogFolderKind.Databases, CatalogGroup.Database, [])])
            {
                DefaultDatabase = "postgres",
            },
        ];
        backend.CatalogNames.AddRange(["postgres", "sales"]);
        backend.Metadata[string.Empty] =
            [new("schema/public", "public", DatabaseObjectKind.Schema, null, null, null, null, null, null, new Dictionary<string, string?>())];
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await shell.Explorer.LoadHiddenAsync();
        var node = Assert.Single(shell.Explorer.Items.OfType<ConnectionNodeViewModel>());
        await shell.Explorer.ConnectAsync(node);
        await node.Loading;
        var folder = node.Children.OfType<CatalogFolderViewModel>().Single();
        await folder.ReloadAsync();
        return (shell, node, folder);
    }

    [Fact]
    public async Task OtherDatabase_OpensItsOwnSessionWhenExpanded()
    {
        var backend = new FakeBackend();
        var (shell, node, folder) = await OpenAsync(backend);
        var other = folder.Items.OfType<DatabaseNodeViewModel>().Single(d => !d.IsConnected && d.Name != node.Workspace!.Profile.DatabaseOrCatalog);

        other.IsExpanded = true;
        await other.Loading;

        Assert.Equal([null, other.Name], backend.OpenedDatabases);
        Assert.True(other.IsConnected);
        Assert.NotSame(node.Workspace, other.Workspace);
        Assert.Equal(other.Name, other.Workspace!.Profile.DatabaseOrCatalog);
        Assert.Contains(other.Name, other.Workspace.Title, StringComparison.Ordinal);
        Assert.DoesNotContain(other.Name, node.Workspace!.Title, StringComparison.Ordinal);
        Assert.NotEmpty(other.Children);
        shell.Explorer.SelectedItem = other;
        Assert.Same(other.Workspace, shell.Explorer.SelectedSession);
    }

    [Fact]
    public async Task ReadingTheFolderAgain_KeepsTheOpenSession()
    {
        var backend = new FakeBackend();
        var (_, _, folder) = await OpenAsync(backend);
        var other = folder.Items.OfType<DatabaseNodeViewModel>().Last();
        await other.ConnectAsync();
        var workspace = other.Workspace;

        await folder.ReloadAsync();

        var again = folder.Items.OfType<DatabaseNodeViewModel>().Single(d => d.Name == other.Name);
        Assert.NotSame(other, again);
        Assert.Same(workspace, again.Workspace);
        Assert.Null(other.Workspace);
        Assert.Equal(2, backend.OpenedDatabases.Count);
    }

    [Fact]
    public async Task ClosingTheSession_LeavesTheConnectionOpen()
    {
        var backend = new FakeBackend();
        var (_, node, folder) = await OpenAsync(backend);
        var other = folder.Items.OfType<DatabaseNodeViewModel>().Last();
        await other.ConnectAsync();

        await other.Workspace!.CloseCommand.ExecuteAsync(null);

        Assert.False(other.IsConnected);
        Assert.True(node.IsConnected);
    }

    [Fact]
    public async Task FailureToOpen_IsALineUnderTheDatabase()
    {
        var backend = new FakeBackend();
        var (_, _, folder) = await OpenAsync(backend);
        var other = folder.Items.OfType<DatabaseNodeViewModel>().Last();
        backend.OpenError = Error.Validation("session.test", "banco indisponível");

        await other.ConnectAsync();

        var line = Assert.IsType<ExplorerLeafViewModel>(Assert.Single(other.Children));
        Assert.Equal("banco indisponível", line.Name);
    }
}
