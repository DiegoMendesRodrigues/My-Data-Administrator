using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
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

    private static async Task<(ConnectionTreeViewModel Tree, ConnectionNodeViewModel Node)> OpenAsync(FakeBackend backend, bool hasSchemas, SchemaFolder[]? folders = null)
    {
        backend.Connections.Add(ShellAndPagesTests.Dto("Banco"));
        backend.Connectors = [new ConnectorDto("sqlite", "SQLite", "Relational", ["None"], HasSchemas: hasSchemas, SchemaFolders: folders ?? Folders)];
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
    public async Task RefreshingManyObjectsAtTheRoot_DrawsThemOnce()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [.. Enumerable.Range(0, 500).Select(i => Object("table/t" + i, DatabaseObjectKind.Table))];
        var (_, node) = await OpenAsync(backend, hasSchemas: false);
        var changes = 0;
        node.Children.CollectionChanged += (_, _) => changes++;

        await node.Workspace!.RefreshObjectsAsync();

        Assert.Equal(500, node.Children.OfType<MetadataFolderViewModel>().First().Items.Count);
        Assert.InRange(changes, 1, 20);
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

    private static readonly SchemaFolder[] WithIndexes = [SchemaFolder.Tables, SchemaFolder.Indexes];

    private static DatabaseObject Index(string table, string name) => new(
        $"index/public/{table}/{name}", name, DatabaseObjectKind.Index, "table/public/" + table, "public", null, null, null, null,
        new Dictionary<string, string?> { [DatabaseObject.TableProperty] = table });

    private static async Task<(ConnectionNodeViewModel Node, MetadataNodeViewModel Schema, LazyObjectsFolderViewModel Folder)> OpenSchemaAsync(FakeBackend backend)
    {
        backend.Metadata[string.Empty] = [Object("schema/public", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/public"] = [Object("table/public/clientes", DatabaseObjectKind.Table)];
        var (_, node) = await OpenAsync(backend, hasSchemas: true, WithIndexes);
        var schema = Assert.Single(Assert.IsType<SchemasFolderViewModel>(Assert.Single(node.Children)).Items);
        schema.IsExpanded = true;
        await schema.Loading;
        return (node, schema, schema.DisplayChildren.OfType<LazyObjectsFolderViewModel>().Single());
    }

    [Fact]
    public async Task IndexesFolder_ReadsOnlyWhenOpened_AndSaysTheTableOfEachIndex()
    {
        var backend = new FakeBackend();
        backend.Indexes["schema/public"] = [Index("clientes", "ix_cidade")];
        var (_, schema, folder) = await OpenSchemaAsync(backend);

        Assert.Empty(backend.IndexRequests);
        Assert.Null(folder.EmptyTip);
        Assert.Single(folder.Items);

        folder.IsExpanded = true;
        await folder.Loading;

        Assert.Equal(["schema/public"], backend.IndexRequests);
        Assert.Equal(["ix_cidade (clientes)"], Names(folder.Items));
        Assert.DoesNotContain(schema.Children, c => c.Object.Kind == DatabaseObjectKind.Index);
    }

    [Fact]
    public async Task IndexesFolder_WithoutIndexes_SaysSoOnlyAfterReading()
    {
        var (_, _, folder) = await OpenSchemaAsync(new FakeBackend());

        folder.IsExpanded = true;
        await folder.Loading;

        Assert.Empty(folder.Items);
        Assert.Equal(Strings.FolderEmptyTip, folder.EmptyTip);
    }

    [Fact]
    public async Task IndexesFolder_ThatFails_ShowsTheErrorAndReadsAgain()
    {
        var backend = new FakeBackend { IndexFailure = Error.Validation("x.denied", "sem permissão") };
        var (_, _, folder) = await OpenSchemaAsync(backend);

        folder.IsExpanded = true;
        await folder.Loading;

        Assert.IsType<ExplorerLeafViewModel>(Assert.Single(folder.Items));
        Assert.Null(folder.EmptyTip);

        backend.IndexFailure = null;
        backend.Indexes["schema/public"] = [Index("clientes", "ix")];
        folder.IsExpanded = false;
        folder.IsExpanded = true;
        await folder.Loading;

        Assert.Equal(["ix (clientes)"], Names(folder.Items));
    }

    [Fact]
    public async Task ReloadingTheSchema_ReadsAnOpenIndexesFolderAgain_AndForgetsAClosedOne()
    {
        var backend = new FakeBackend();
        backend.Indexes["schema/public"] = [Index("clientes", "a")];
        var (_, schema, folder) = await OpenSchemaAsync(backend);
        folder.IsExpanded = true;
        await folder.Loading;

        backend.Indexes["schema/public"] = [Index("clientes", "a"), Index("clientes", "b")];
        await schema.ReloadChildrenAsync();

        Assert.Same(folder, schema.DisplayChildren.OfType<LazyObjectsFolderViewModel>().Single());
        Assert.True(folder.IsExpanded);
        Assert.Equal(["a (clientes)", "b (clientes)"], Names(folder.Items));

        folder.IsExpanded = false;
        var requests = backend.IndexRequests.Count;
        await schema.Children[0].ReloadChildrenAsync();

        Assert.Equal(requests, backend.IndexRequests.Count);
        Assert.IsType<ExplorerLeafViewModel>(Assert.Single(folder.Items));
    }

    [Fact]
    public async Task Filter_FindsALoadedIndex()
    {
        var backend = new FakeBackend();
        backend.Indexes["schema/public"] = [Index("clientes", "ix_cidade"), Index("clientes", "ix_nome")];
        var (node, _, folder) = await OpenSchemaAsync(backend);
        folder.IsExpanded = true;
        await folder.Loading;

        node.Workspace!.ObjectFilter = "cidade";

        Assert.True(folder.IsVisible);
        Assert.Equal([true, false], folder.Items.OfType<MetadataNodeViewModel>().Select(i => i.IsVisible));
    }

    [Fact]
    public async Task IndexesAtTheRoot_HaveTheirFolder()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [Object("table/a", DatabaseObjectKind.Table)];
        backend.Indexes[string.Empty] = [Index("a", "ix")];
        var (_, node) = await OpenAsync(backend, hasSchemas: false, WithIndexes);
        var folder = node.Children.OfType<LazyObjectsFolderViewModel>().Single();

        folder.IsExpanded = true;
        await folder.Loading;
        await node.Workspace!.RefreshObjectsAsync();
        await folder.Loading;

        Assert.Same(folder, node.Children.OfType<LazyObjectsFolderViewModel>().Single());
        Assert.Equal(["ix (a)"], Names(folder.Items));
        Assert.Equal(2, backend.IndexRequests.Count);
    }

    [Fact]
    public async Task DataTypesAndAggregates_AreReadOnlyWhenTheirFolderOpens_AndForgottenWithTheSchema()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [Object("schema/public", DatabaseObjectKind.Schema)];
        backend.Indexes["schema/public"] = [Object("datatype/public/mood", DatabaseObjectKind.DataType), Object("aggregate/public/total(integer)", DatabaseObjectKind.Aggregate)];
        var (_, node) = await OpenAsync(backend, hasSchemas: true, [SchemaFolder.Tables, SchemaFolder.Sequences, SchemaFolder.DataTypes, SchemaFolder.Aggregates]);
        var schema = Assert.Single(Assert.IsType<SchemasFolderViewModel>(Assert.Single(node.Children)).Items);
        schema.IsExpanded = true;
        await schema.Loading;

        Assert.Equal([Strings.FolderTables, Strings.FolderSequences, Strings.FolderDataTypes, Strings.FolderAggregates], Names(schema.DisplayChildren));
        Assert.Empty(backend.IndexRequests);

        var types = schema.DisplayChildren.OfType<LazyObjectsFolderViewModel>().First();
        types.IsExpanded = true;
        await types.Loading;

        Assert.Equal(["mood"], Names(types.Items));
        Assert.Single(backend.IndexRequests);

        types.IsExpanded = false;
        await schema.ReloadChildrenAsync();

        Assert.IsType<ExplorerLeafViewModel>(Assert.Single(types.Items));
        Assert.Null(types.EmptyTip);
    }

    [Fact]
    public async Task Packages_ComeAfterProcedures_AndAreReadOnlyWhenTheirFolderOpens()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [Object("schema/public", DatabaseObjectKind.Schema)];
        backend.Indexes["schema/public"] = [Object("package/public/payroll", DatabaseObjectKind.Package)];
        var (_, node) = await OpenAsync(backend, hasSchemas: true, [SchemaFolder.Procedures, SchemaFolder.Sequences, SchemaFolder.Packages]);
        var schema = Assert.Single(Assert.IsType<SchemasFolderViewModel>(Assert.Single(node.Children)).Items);
        schema.IsExpanded = true;
        await schema.Loading;

        Assert.Equal([Strings.FolderTables, Strings.FolderProcedures, Strings.FolderPackages, Strings.FolderSequences], Names(schema.DisplayChildren));
        Assert.Empty(backend.IndexRequests);

        var packages = schema.DisplayChildren.OfType<LazyObjectsFolderViewModel>().Single();
        packages.IsExpanded = true;
        await packages.Loading;

        Assert.Equal(["payroll"], Names(packages.Items));
    }

    [Fact]
    public async Task SynonymsAndTriggers_HaveTheirFolders_AndATriggerShowsItsTable()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [Object("schema/public", DatabaseObjectKind.Schema)];
        var trigger = Object("trigger/public/a/audit", DatabaseObjectKind.Trigger) with
        {
            Properties = new Dictionary<string, string?> { [DatabaseObject.TableProperty] = "a" },
        };
        backend.Indexes["schema/public"] = [Object("synonym/public/staff", DatabaseObjectKind.Synonym), trigger];
        var (_, node) = await OpenAsync(backend, hasSchemas: true, [SchemaFolder.Tables, SchemaFolder.Synonyms, SchemaFolder.Triggers]);
        var schema = Assert.Single(Assert.IsType<SchemasFolderViewModel>(Assert.Single(node.Children)).Items);
        schema.IsExpanded = true;
        await schema.Loading;

        Assert.Equal([Strings.FolderTables, Strings.FolderSynonyms, Strings.FolderTriggers], Names(schema.DisplayChildren));
        Assert.Empty(backend.IndexRequests);

        var folders = schema.DisplayChildren.OfType<LazyObjectsFolderViewModel>().ToList();
        foreach (var folder in folders)
        {
            folder.IsExpanded = true;
            await folder.Loading;
        }

        Assert.Equal(["staff"], Names(folders[0].Items));
        Assert.Equal(["audit (a)"], Names(folders[1].Items));
    }

    [Fact]
    public async Task ForeignTables_HaveTheirFolder_AndAreNotChanged()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [Object("schema/public", DatabaseObjectKind.Schema)];
        var foreign = Object("table/public/remota", DatabaseObjectKind.Table) with
        {
            Properties = new Dictionary<string, string?> { [DatabaseObject.ForeignProperty] = "true" },
        };
        backend.Metadata["schema/public"] = [Object("table/public/local", DatabaseObjectKind.Table), foreign];
        var (_, node) = await OpenAsync(backend, hasSchemas: true, [SchemaFolder.Tables, SchemaFolder.ForeignTables]);
        var schema = Assert.Single(Assert.IsType<SchemasFolderViewModel>(Assert.Single(node.Children)).Items);
        schema.IsExpanded = true;
        await schema.Loading;

        var folders = schema.DisplayChildren.OfType<MetadataFolderViewModel>().ToList();
        Assert.Equal([Strings.FolderTables, Strings.FolderForeignTables], folders.Select(f => f.Name));
        var local = Assert.IsType<MetadataNodeViewModel>(Assert.Single(folders[0].Items));
        var remote = Assert.IsType<MetadataNodeViewModel>(Assert.Single(folders[1].Items));
        Assert.True(local.IsLocalTable);
        Assert.True(remote.IsTable);
        Assert.False(remote.IsLocalTable);

        var workspace = node.Workspace!;
        workspace.SelectedNode = local;
        Assert.True(workspace.DropTableCommand.CanExecute(null));
        workspace.SelectedNode = remote;
        Assert.False(workspace.DropTableCommand.CanExecute(null));
        Assert.False(workspace.RenameTableCommand.CanExecute(null));
        Assert.True(workspace.OpenDataCommand.CanExecute(null));
    }

    [Fact]
    public async Task RootThatFails_ShowsTheErrorUnderTheConnection_AndReadsAgain()
    {
        var backend = new FakeBackend { MetadataFailure = Error.Validation("x.denied", "sem permissão") };
        backend.Metadata[string.Empty] = [Object("schema/public", DatabaseObjectKind.Schema)];
        var (_, node) = await OpenAsync(backend, hasSchemas: true);
        node.IsExpanded = true;

        var line = Assert.IsType<ExplorerLeafViewModel>(Assert.Single(node.Children));
        Assert.Contains("sem permissão", line.Name, StringComparison.Ordinal);

        backend.MetadataFailure = null;
        node.IsExpanded = false;
        node.IsExpanded = true;
        await node.Loading;

        Assert.IsType<SchemasFolderViewModel>(Assert.Single(node.Children));
    }

    [Fact]
    public async Task Filter_DoesNotHideAFailedSchema()
    {
        var backend = new FakeBackend();
        backend.Metadata[string.Empty] = [Object("schema/public", DatabaseObjectKind.Schema)];
        var (_, node) = await OpenAsync(backend, hasSchemas: true, WithIndexes);
        var folder = Assert.IsType<SchemasFolderViewModel>(Assert.Single(node.Children));
        var schema = Assert.Single(folder.Items);
        backend.MetadataFailure = Error.Validation("x.denied", "sem permissão");
        schema.IsExpanded = true;
        await schema.Loading;

        node.Workspace!.ObjectFilter = "nada";

        Assert.True(schema.IsVisible);
        Assert.True(folder.IsVisible);
    }

    [Fact]
    public async Task Filter_DoesNotHideAFailedIndexesFolder()
    {
        var backend = new FakeBackend { IndexFailure = Error.Validation("x.denied", "sem permissão") };
        var (node, schema, folder) = await OpenSchemaAsync(backend);
        folder.IsExpanded = true;
        await folder.Loading;

        node.Workspace!.ObjectFilter = "nada";

        Assert.True(folder.IsVisible);
        Assert.True(schema.IsVisible);
        Assert.IsType<ExplorerLeafViewModel>(Assert.Single(folder.Items));
    }
}
