using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

public sealed class ExplorerSchemaTests
{
    private static readonly SchemaFolder[] Folders =
        [SchemaFolder.Tables, SchemaFolder.Views, SchemaFolder.MaterializedViews, SchemaFolder.Functions, SchemaFolder.Procedures, SchemaFolder.Sequences];

    private static DatabaseObject Object(string id, DatabaseObjectKind kind) =>
        new(id, id[(id.LastIndexOf('/') + 1)..], kind, null, null, null, null, null, null, new Dictionary<string, string?>());

    private static async Task<(ConnectionTreeViewModel Tree, ConnectionNodeViewModel Node)> OpenAsync(FakeBackend backend, bool hasSchemas)
    {
        backend.Connections.Add(ShellAndPagesTests.Dto("Banco"));
        backend.Connectors = [new ConnectorDto("sqlite", "SQLite", "Relational", ["None"], HasSchemas: hasSchemas, SchemaFolders: Folders)];
        var (shell, connections, _) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        var node = Assert.Single(shell.Explorer.Items.OfType<ConnectionNodeViewModel>());
        await shell.Explorer.ConnectAsync(node);
        await node.Loading;
        return (shell.Explorer, node);
    }

    private static List<string> Names(IEnumerable<object> lines) =>
        [.. lines.Select(l => l switch { MetadataFolderViewModel f => f.Name, MetadataNodeViewModel n => n.Name, SchemasFolderViewModel s => s.Name, _ => string.Empty })];

    [Fact]
    public async Task Schemas_GoInTheirFolder_AndASingleOneOpensWithTheConnection()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [Object("schema/public", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/public"] = [Object("table/public/a", DatabaseObjectKind.Table), Object("procedure/public/p", DatabaseObjectKind.Procedure)];
        var (_, node) = await OpenAsync(backend, hasSchemas: true);
        node.IsExpanded = true;

        var folder = Assert.IsType<SchemasFolderViewModel>(Assert.Single(node.Children));
        Assert.True(folder.IsExpanded);
        var schema = Assert.Single(folder.Items);
        await schema.Loading;

        Assert.True(schema.IsExpanded);
        Assert.Equal(
            [Strings.FolderTables, Strings.FolderViews, Strings.FolderMaterializedViews, Strings.FolderFunctions, Strings.FolderProcedures, Strings.FolderSequences],
            Names(schema.DisplayChildren));
        var views = schema.DisplayChildren.OfType<MetadataFolderViewModel>().Single(f => f.Name == Strings.FolderViews);
        Assert.Empty(views.Items);
        Assert.Equal(Strings.FolderEmptyTip, views.EmptyTip);
    }

    [Fact]
    public async Task Refresh_KeepsTheSchemasFolderClosed()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [Object("schema/a", DatabaseObjectKind.Schema), Object("schema/b", DatabaseObjectKind.Schema)];
        var (_, node) = await OpenAsync(backend, hasSchemas: true);
        var folder = Assert.IsType<SchemasFolderViewModel>(Assert.Single(node.Children));
        folder.IsExpanded = false;

        await node.Workspace!.RefreshObjectsAsync();

        Assert.Same(folder, Assert.Single(node.Children));
        Assert.False(folder.IsExpanded);
        Assert.Equal(["a", "b"], Names(folder.Items));
    }

    [Fact]
    public async Task ObjectsAtTheRoot_GoInTheSameFolders()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [Object("table/a", DatabaseObjectKind.Table), Object("view/v", DatabaseObjectKind.View)];
        var (_, node) = await OpenAsync(backend, hasSchemas: false);

        Assert.Equal(
            [Strings.FolderTables, Strings.FolderViews, Strings.FolderMaterializedViews, Strings.FolderFunctions, Strings.FolderProcedures, Strings.FolderSequences],
            Names(node.Children));
        node.Children.OfType<MetadataFolderViewModel>().First().IsExpanded = true;

        await node.Workspace!.RefreshObjectsAsync();

        Assert.True(node.Children.OfType<MetadataFolderViewModel>().First().IsExpanded);
    }

    [Fact]
    public async Task ASchemaWithMoreObjectsThanTheLimit_SaysSo()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [Object("schema/public", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/public"] = [.. Enumerable.Range(0, 10_001).Select(i => Object("table/public/t" + i, DatabaseObjectKind.Table))];
        var (_, node) = await OpenAsync(backend, hasSchemas: true);
        var schema = Assert.Single(Assert.IsType<SchemasFolderViewModel>(Assert.Single(node.Children)).Items);
        schema.IsExpanded = true;
        await schema.Loading;

        Assert.Equal(10_000, schema.Children.Count);
        Assert.IsType<ExplorerLeafViewModel>(schema.DisplayChildren[^1]);
    }
}
