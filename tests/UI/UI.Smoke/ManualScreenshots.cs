using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Desktop;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Compare;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Model;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Search;
using MyDataAdministrator.Presentation.ViewModels.TableDesigner;
using MyDataAdministrator.Presentation.ViewModels.Transfer;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>Identifiers of the screenshots of the user manual; each one is the name of a PNG file.</summary>
public static class ManualShots
{
    /// <summary>All the screenshots, in the order they are taken.</summary>
    public static IReadOnlyList<string> Ids { get; } =
    [
        "connection-type", "connection-settings", "main-window", "explorer-tree", "editor-results", "chart",
        "confirmation", "table-data", "table-filter", "row-edit", "export-panel", "import-panel",
        "admin-create-table", "history", "audit", "model-tree", "model-diagram", "search", "data-generator",
        "queries-plan", "backup", "snippets", "preferences", "shortcuts", "ai-page", "transfer", "compare-schema",
    ];
}

/// <summary>
/// Takes the screenshots of the user manual from the real application, rendered headless. It runs only with
/// MDA_MANUAL_SCREENSHOTS (output folder) and MDA_MANUAL_CULTURE set, one culture per process.
/// </summary>
public sealed class ManualScreenshots
{
    private static readonly string[] Cultures = ["pt-BR", "pt-PT", "en", "es", "de", "fr"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Capture()
    {
        var output = Environment.GetEnvironmentVariable("MDA_MANUAL_SCREENSHOTS");
        var name = Environment.GetEnvironmentVariable("MDA_MANUAL_CULTURE");
        if (string.IsNullOrWhiteSpace(output) || string.IsNullOrWhiteSpace(name))
        {
            Assert.Skip("Set MDA_MANUAL_SCREENSHOTS and MDA_MANUAL_CULTURE to take the screenshots of the manual.");
        }

        Assert.Contains(name, Cultures);
        var culture = CultureInfo.GetCultureInfo(name);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        Strings.Culture = culture;

        var repository = RepositoryRoot();
        var folder = Path.Combine(Path.GetFullPath(output, repository), name);
        Directory.CreateDirectory(folder);

        var script = Path.Combine(repository, "docs", "manual", name, "demo.sql");
        if (!File.Exists(script))
        {
            script = Path.Combine(repository, "docs", "manual", "pt-BR", "demo.sql");
        }

        // The working folder holds the demo files, so the screens show "demo.db" and no path of the machine.
        var work = Path.Combine(Path.GetTempPath(), "mda-manual", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var previous = Environment.CurrentDirectory;
        Environment.CurrentDirectory = work;
        try
        {
            var demo = await Demo.CreateAsync(await File.ReadAllTextAsync(script, Ct), work);
            var host = DesktopHost.Build(
                [],
                new AppPaths("data"),
                services => services
                    .AddSingleton<IPathPickerService>(new FixedPathPicker("demo-backup.db"))
                    .AddSingleton<IDataLocationService>(new FixedDataLocation()));
            var failures = new List<string>();
            try
            {
                await host.StartAsync(Ct);
                await using (var scope = host.Services.CreateAsyncScope())
                {
                    Assert.True((await scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct)).IsSuccess);
                }

                await HeadlessSession.Current.Dispatch(
                    async Task<bool> () =>
                    {
                        CultureInfo.CurrentCulture = culture;
                        CultureInfo.CurrentUICulture = culture;
                        await new Tour(host, demo, folder, failures).RunAsync();
                        return true;
                    },
                    Ct);
            }
            finally
            {
                await host.StopAsync(CancellationToken.None);
                if (host is IAsyncDisposable disposable)
                {
                    await disposable.DisposeAsync();
                }

                SqliteConnection.ClearAllPools();
            }

            Assert.True(failures.Count == 0, "Screenshots not taken:\n" + string.Join("\n", failures));
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            try
            {
                Directory.Delete(work, recursive: true);
            }
            catch (IOException ex)
            {
                TestContext.Current.SendDiagnosticMessage($"Could not delete {work}: {ex.Message}");
            }
        }
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MyDataAdministrator.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The repository root was not found.");
    }

    private sealed class FixedPathPicker(string path) : IPathPickerService
    {
        public Task<string?> PickSaveAsync(string suggestedName, CancellationToken cancellationToken) => Task.FromResult<string?>(path);

        public Task<string?> PickOpenAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(path);

        public Task<string?> PickFolderAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    // The preferences show the usual folder, not the temporary one of this run (which names the user).
    private sealed class FixedDataLocation : IDataLocationService
    {
        public string ConfiguredFolder => OperatingSystem.IsWindows() ? @"%LOCALAPPDATA%\MyDataAdministrator" : "~/.local/share/MyDataAdministrator";

        public bool IsOverridden => false;

        public DataFolderResult Change(string folder) => new(DataFolderProblem.None);
    }

    private sealed record Table(string Name, IReadOnlyList<string> Columns);

    /// <summary>The demo database; its names are translated in each language, so they are read from it.</summary>
    private sealed record Demo(Table Customers, Table Products, Table Orders, Table Items, string City, string ProductsCsv)
    {
        public static async Task<Demo> CreateAsync(string script, string work)
        {
            var path = Path.Combine(work, "demo.db");
            await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            await connection.OpenAsync(Ct);
            await ExecuteAsync(connection, script);

            var tables = new List<Table>();
            foreach (var table in await ReadAsync(connection, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY rowid"))
            {
                tables.Add(new Table(table[0], [.. (await ReadAsync(connection, $"SELECT name FROM pragma_table_info('{table[0]}') ORDER BY cid")).Select(r => r[0])]));
            }

            Assert.True(tables.Count >= 4, "demo.sql must create customers, products, orders and order items.");
            var customers = tables[0];
            var city = (await ReadAsync(connection, $"SELECT {customers.Columns[2]} FROM {customers.Name} GROUP BY 1 ORDER BY COUNT(*) DESC, 1 LIMIT 1"))[0][0];

            var products = tables[1];
            var rows = await ReadAsync(connection, $"SELECT * FROM {products.Name} LIMIT 5");
            var csv = new List<string> { string.Join(',', products.Columns) };
            csv.AddRange(rows.Select((row, i) => string.Join(',', row.Select((v, c) => c == 0 ? (101 + i).ToString(CultureInfo.InvariantCulture) : "\"" + v + "\""))));
            var csvPath = Path.Combine(work, products.Name + ".csv");
            await File.WriteAllLinesAsync(csvPath, csv, Ct);

            // The copy that differs, for the comparison, and an empty one, for the transfer.
            File.Copy(path, Path.Combine(work, "demo2.db"));
            await using (var other = new SqliteConnection($"Data Source={Path.Combine(work, "demo2.db")};Pooling=False"))
            {
                await other.OpenAsync(Ct);
                await ExecuteAsync(
                    other,
                    $"ALTER TABLE {customers.Name} ADD COLUMN email TEXT; DROP TABLE {tables[3].Name};");
            }

            await using (var empty = new SqliteConnection($"Data Source={Path.Combine(work, "demo3.db")};Pooling=False"))
            {
                await empty.OpenAsync(Ct);
                await ExecuteAsync(empty, "PRAGMA user_version = 1");
            }

            return new Demo(customers, products, tables[2], tables[3], city, products.Name + ".csv");
        }

        private static async Task ExecuteAsync(SqliteConnection connection, string sql)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(Ct);
        }

        private static async Task<List<string[]>> ReadAsync(SqliteConnection connection, string sql)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await using var reader = await command.ExecuteReaderAsync(Ct);
            var rows = new List<string[]>();
            while (await reader.ReadAsync(Ct))
            {
                rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(i => Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)!)]);
            }

            return rows;
        }
    }

    private sealed class Tour(IHost host, Demo demo, string folder, List<string> failures)
    {
        private const string Connection = "Demo";
        private MainWindow _window = null!;
        private ShellViewModel _shell = null!;
        private SessionWorkspaceViewModel _workspace = null!;

        public async Task RunAsync()
        {
            _window = new MainWindow { DataContext = host.Services.GetRequiredService<ShellViewModel>(), Width = 1280, Height = 800 };
            _window.Show();
            Pump();
            await Task.Delay(300, Ct);
            Light();
            _shell = (ShellViewModel)_window.DataContext!;

            await ShotsAsync(["connection-type", "connection-settings"], ConnectionFormAsync);
            await OpenConnectionAsync(Connection);
            _workspace = Assert.IsType<SessionWorkspaceViewModel>(_shell.CurrentPage);
            await _shell.LastNavigation;
            Pump();

            await ShotsAsync(["main-window", "explorer-tree"], ExplorerAsync);
            await ShotsAsync(["editor-results"], EditorAsync);
            await ShotsAsync(["chart"], ChartAsync);
            await ShotsAsync(["table-data", "table-filter", "row-edit", "export-panel"], TableDataAsync);
            await ShotsAsync(["confirmation"], ConfirmationAsync);
            await ShotsAsync(["import-panel"], ImportAsync);
            await ShotsAsync(["admin-create-table"], CreateTableAsync);
            await ShotsAsync(["history"], () => PageAsync("history", _shell.HistoryPage));
            await ShotsAsync(["audit"], () => PageAsync("audit", _shell.AuditPage));
            await ShotsAsync(["model-tree", "model-diagram"], ModelAsync);
            await ShotsAsync(["search"], SearchAsync);
            await ShotsAsync(["data-generator"], GeneratorAsync);
            await ShotsAsync(["queries-plan"], PlanAsync);
            await ShotsAsync(["backup"], BackupAsync);
            await ShotsAsync(["snippets"], SnippetsAsync);
            await ShotsAsync(["preferences"], PreferencesAsync);
            await ShotsAsync(["shortcuts"], ShortcutsAsync);
            await ShotsAsync(["ai-page"], () => PageAsync("ai-page", _shell.AiPage));
            await ShotsAsync(["transfer"], TransferAsync);
            await ShotsAsync(["compare-schema"], CompareAsync);

            foreach (var workspace in _shell.NavigationItems.OfType<SessionWorkspaceViewModel>().ToList())
            {
                await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
            }

            _window.Close();
        }

        // A step that fails records the ids it did not produce and lets the others run.
        private async Task ShotsAsync(string[] ids, Func<Task> step)
        {
            foreach (var id in ids)
            {
                File.Delete(Path.Combine(folder, id + ".png"));
            }

            try
            {
                await step();
            }
            catch (Exception ex)
            {
                foreach (var id in ids.Where(id => !File.Exists(Path.Combine(folder, id + ".png"))))
                {
                    failures.Add($"{id}: {ex.GetType().Name}: {ex.Message}");
                }
            }

            foreach (var owned in _window.OwnedWindows.ToList())
            {
                owned.Close();
            }

            Pump();
        }

        private async Task ConnectionFormAsync()
        {
            var connections = _shell.ConnectionsPage;
            _shell.NewConnectionCommand.Execute(null);
            await WaitAsync(() => connections.Editor is { Connectors.Count: > 0 });
            var editor = connections.Editor!;
            Pump();
            var dialog = _window.ConnectionDialog!;
            Find<ListBox>(dialog, "ConnectorBox").SelectedItem = editor.Connectors.Single(c => c.Value == "sqlite");
            Pump();
            Save(dialog, "connection-type");
            Find<Button>(dialog, "NextButton").Command!.Execute(null);
            Pump();
            editor.Name = Connection;
            editor.Endpoint = "demo.db";
            await editor.TestCommand.ExecuteAsync(null);
            Assert.False(editor.TestFailed, editor.TestResult);
            Pump();
            Save(dialog, "connection-settings");
            await editor.SaveCommand.ExecuteAsync(null);
            Assert.Null(editor.Message);
            await WaitAsync(() => connections.Connections.Count == 1);
        }

        private async Task OpenConnectionAsync(string name)
        {
            if (_shell.ConnectionsPage.Connections.All(c => c.Name != name))
            {
                var file = name == Connection ? "demo.db" : name == "Demo 2" ? "demo2.db" : "demo3.db";
                await using var scope = host.Services.CreateAsyncScope();
                Assert.True((await scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>().ExecuteAsync(
                    new CreateConnectionRequest(name, "sqlite", "Local", "None", file, null, null, null, false, false, 15), Ct)).IsSuccess);
            }

            await _shell.ConnectPage.OnNavigatedToAsync();
            await _shell.ConnectionsPage.Connections.Single(c => c.Name == name).OpenCommand.ExecuteAsync(null);
            await _shell.LastNavigation;
            Pump();
        }

        private async Task<MetadataNodeViewModel> TableNodeAsync(string table)
        {
            var main = Assert.Single(_workspace.Objects);
            main.IsExpanded = true;
            await main.Loading;
            return main.Children.Single(c => c.Name == table);
        }

        private async Task ExplorerAsync()
        {
            var customers = await TableNodeAsync(demo.Customers.Name);
            var connection = _shell.Explorer.Items.OfType<ConnectionNodeViewModel>()
                .Concat(_shell.Explorer.Items.OfType<ConnectionFolderViewModel>().SelectMany(f => f.Items.OfType<ConnectionNodeViewModel>()))
                .Single(n => n.Name == Connection);
            connection.IsExpanded = true;
            Pump();
            connection.Children.OfType<MetadataFolderViewModel>().Single(f => f.Name == Strings.FolderTables).IsExpanded = true;
            Pump();
            _workspace.Document.SetText($"SELECT *\nFROM {demo.Customers.Name}\nORDER BY {demo.Customers.Columns[1]};");
            await SettleAsync();
            Save(_window, "main-window");

            customers.IsExpanded = true;
            await customers.Loading;
            Pump();
            var columns = customers.Children.OfType<MetadataNodeViewModel>().ToList();
            await SettleAsync();
            var line = Find<TreeView>(_window, "ObjectTree").GetVisualDescendants().OfType<TreeViewItem>()
                .FirstOrDefault(i => i.DataContext is MetadataFolderViewModel { Kind: FolderKind.Columns } f && ReferenceEquals(f.Parent, customers));
            if (line is not null)
            {
                line.IsExpanded = true;
            }

            await SettleAsync();
            Assert.Contains(Find<TreeView>(_window, "ObjectTree").GetVisualDescendants().OfType<TextBlock>(), t => t.Text == demo.Customers.Columns[2]);
            Save(_window, "explorer-tree");
        }

        private async Task RunSqlAsync(string sql)
        {
            _workspace.Document.SetText(sql);
            Pump();
            await _workspace.ExecuteCommand.ExecuteAsync(false);
            await WaitAsync(() => !_workspace.IsRunning);
            Assert.False(_workspace.StatusIsError, _workspace.Status);
            Pump();
        }

        private async Task EditorAsync()
        {
            var (c, o) = (demo.Customers, demo.Orders);

            // Some history and audit entries of writes, which change nothing.
            await RunSqlAsync($"UPDATE {c.Name} SET {c.Columns[2]} = {c.Columns[2]} WHERE {c.Columns[0]} = 1;");
            await RunSqlAsync($"UPDATE {demo.Products.Name} SET {demo.Products.Columns[3]} = {demo.Products.Columns[3]} WHERE {demo.Products.Columns[0]} = 2;");
            await RunSqlAsync($"SELECT COUNT(*) FROM {demo.Products.Name};");
            await RunSqlAsync(
                $"SELECT c.{c.Columns[1]}, c.{c.Columns[2]},\n       COUNT(o.{o.Columns[0]}) AS {o.Name}, SUM(o.{o.Columns[3]}) AS {o.Columns[3]}\n"
                + $"FROM {c.Name} c\nJOIN {o.Name} o ON o.{o.Columns[1]} = c.{c.Columns[0]}\nGROUP BY c.{c.Columns[1]}, c.{c.Columns[2]}\nORDER BY {o.Columns[3]} DESC;");
            await WaitAsync(() => _window.GetVisualDescendants().OfType<DataGridRow>().Any());
            await SettleAsync();
            Save(_window, "editor-results");
        }

        private async Task ChartAsync()
        {
            var c = demo.Customers;
            await RunSqlAsync($"SELECT {c.Columns[2]}, COUNT(*) AS {c.Name}\nFROM {c.Name}\nGROUP BY {c.Columns[2]}\nORDER BY 2 DESC, 1;");
            var grid = _workspace.ActiveTab.SelectedResult!;
            grid.ShowChartCommand.Execute(null);
            Pump();
            var chart = grid.Chart;
            chart.Category = chart.Categories[0];
            foreach (var column in chart.Values)
            {
                column.IsSelected = column.Index == 1;
            }

            await SettleAsync();
            Assert.NotNull(chart.Model);
            Save(_window, "chart");
        }

        private async Task ConfirmationAsync()
        {
            _workspace.Document.SetText($"DELETE FROM {demo.Customers.Name};");
            Pump();
            await _workspace.ExecuteCommand.ExecuteAsync(false);
            await SettleAsync();
            Assert.NotNull(_workspace.ActiveTab.Confirmation);
            Save(_window, "confirmation");
            _workspace.ActiveTab.CancelConfirmationCommand.Execute(null);
        }

        private async Task TableDataAsync()
        {
            var c = demo.Customers;
            await RunSqlAsync($"SELECT *\nFROM {c.Name};");
            foreach (var earlier in _workspace.Results.ToList())
            {
                earlier.CloseTab!.Execute(null);
            }

            _workspace.SelectedNode = await TableNodeAsync(c.Name);
            await _workspace.OpenDataCommand.ExecuteAsync(null);
            var result = _workspace.ActiveTab.SelectedResult!;
            var browser = result.Browser!;
            await WaitAsync(() => !browser.IsLoading && result.Rows.Count > 0);
            var grid = Find<Grid>(_window, "EditorGrid");
            var editorHeight = grid.RowDefinitions[3].Height;
            grid.RowDefinitions[3].Height = new GridLength(70);
            await SettleAsync();
            Save(_window, "table-data");

            browser.SelectedFilterColumn = browser.FilterColumns.Single(f => f.Value == c.Columns[2]);
            browser.SelectedOperator = browser.Operators.Single(f => f.Value == "Equals");
            browser.FilterValue = demo.City;
            await browser.ApplyCommand.ExecuteAsync(null);
            await WaitAsync(() => !browser.IsLoading);
            await SettleAsync();
            Assert.NotEmpty(result.Rows);
            Save(_window, "table-filter");

            await browser.ClearCommand.ExecuteAsync(null);
            await WaitAsync(() => !browser.IsLoading && result.CanEditRows);
            result.SelectedRow = result.Rows[1];
            Pump();
            result.Editor!.EditSelectedCommand.Execute(null);
            await SettleAsync();
            Assert.True(result.Editor.IsEditing, result.Editor.EditStatus);
            Save(_window, "row-edit");

            result.Editor.CancelEditCommand.Execute(null);
            Pump();
            var button = Find<Button>(_window, "ExportOptionsButton");
            button.Flyout!.ShowAt(button);
            await SettleAsync();
            Save(_window, "export-panel");
            button.Flyout.Hide();
            grid.RowDefinitions[3].Height = editorHeight;
        }

        private async Task ImportAsync()
        {
            var wizard = _workspace.ImportWizard(await TableNodeAsync(demo.Products.Name));
            var dialog = new ImportWindow { DataContext = wizard };
            dialog.Show();
            await wizard.LoadAsync();
            await wizard.NextCommand.ExecuteAsync(null);
            wizard.FilePath = Path.GetFullPath(demo.ProductsCsv);
            await wizard.NextCommand.ExecuteAsync(null);
            await wizard.Previewing;
            await SettleAsync();
            Assert.True(wizard.IsMapping && wizard.Import is { Mapping.Count: > 0 }, wizard.Status ?? wizard.Import?.Status);
            Save(dialog, "import-panel");
            wizard.Stop();
            dialog.Close();
        }

        private async Task CreateTableAsync()
        {
            await _shell.NewTableCommand.ExecuteAsync(null);
            Pump();
            var designer = Assert.IsType<TableDesignerViewModel>(_shell.CurrentPage);
            await designer.Loading;
            foreach (var (index, key) in new[] { (0, true), (1, false), (2, false) })
            {
                var column = designer.DraftColumn(isNew: true);
                (column.Name, column.Type, column.PrimaryKey, column.NotNull) = (demo.Customers.Columns[index], index == 0 ? "INTEGER" : "TEXT", key, true);
                designer.ApplyColumn(column, isNew: true);
            }

            designer.TableName = demo.Customers.Name + "_2";
            await designer.SaveCommand.ExecuteAsync(null);
            await SettleAsync();
            Assert.True(designer.IsConfirming, designer.Status);
            Save(_window, "admin-create-table");

            // Nothing is created: the other screenshots show the database as the script made it.
            _shell.CloseTabCommand.Execute(designer);
            _shell.NavigateCommand.Execute(_workspace);
            Pump();
        }

        private async Task PageAsync(string id, PageViewModel page)
        {
            _shell.NavigateCommand.Execute(page);
            await _shell.LastNavigation;
            await SettleAsync(1000);
            Save(_window, id);
        }

        private async Task ModelAsync()
        {
            _shell.NavigateCommand.Execute(_shell.ModelPage);
            await _shell.LastNavigation;
            Pump();
            var page = (ModelViewModel)_shell.ModelPage;
            await page.ReadCommand.ExecuteAsync(null);
            await SettleAsync();
            var tree = Find<TreeView>(_window, "ModelTree");
            foreach (var item in tree.GetVisualDescendants().OfType<TreeViewItem>().ToList())
            {
                item.IsExpanded = true;
                Pump();
            }

            var first = tree.GetVisualDescendants().OfType<TreeViewItem>().Skip(1).FirstOrDefault();
            if (first is not null)
            {
                first.IsExpanded = true;
            }

            await SettleAsync();
            Save(_window, "model-tree");

            var full = new DiagramWindow { DataContext = page, Width = 1280, Height = 800 };
            full.Show();
            await SettleAsync(800);
            Save(full, "model-diagram");
            full.Close();
        }

        private async Task SearchAsync()
        {
            var page = (SearchViewModel)_shell.SearchPage;
            _shell.NavigateCommand.Execute(page);
            await _shell.LastNavigation;
            Pump();
            page.Term = demo.Customers.Columns[0] == demo.Orders.Columns[1] ? demo.Customers.Name : demo.Orders.Columns[1];
            await page.SearchObjectsCommand.ExecuteAsync(null);
            await SettleAsync();
            Assert.NotEmpty(page.Objects);
            Save(_window, "search");
        }

        private async Task GeneratorAsync()
        {
            _shell.NavigateCommand.Execute(_workspace);
            await _shell.LastNavigation;
            var model = _workspace.GenerateData(await TableNodeAsync(demo.Customers.Name));
            var dialog = new GenerateDataWindow { DataContext = model, Width = 1000, Height = 700 };
            dialog.Show();
            await model.LoadAsync();
            await model.NextCommand.ExecuteAsync(null);
            Pump();
            Assert.True(model.IsColumns, model.Status);
            await model.NextCommand.ExecuteAsync(null);
            Assert.True(model.IsPreview, model.Status);
            model.SelectedPreview = model.Previews.First();
            await SettleAsync();
            Save(dialog, "data-generator");
            model.Stop();
            dialog.Close();
        }

        private async Task PlanAsync()
        {
            var (c, o) = (demo.Customers, demo.Orders);
            var page = (QueriesViewModel)_shell.QueriesPage;
            _shell.NavigateCommand.Execute(page);
            await _shell.LastNavigation;
            page.Statement = $"SELECT c.{c.Columns[1]}, o.{o.Columns[3]}\nFROM {c.Name} c\nJOIN {o.Name} o ON o.{o.Columns[1]} = c.{c.Columns[0]}\nORDER BY o.{o.Columns[3]} DESC";
            await page.ExplainCommand.ExecuteAsync(null);
            await SettleAsync();
            Assert.True(page.Plan is { HasTree: true }, page.PlanStatus);
            Save(_window, "queries-plan");
        }

        private async Task BackupAsync()
        {
            var page = (BackupViewModel)_shell.BackupPage;
            _shell.NavigateCommand.Execute(page);
            await _shell.LastNavigation;
            await SettleAsync();
            await page.BackupCommand.ExecuteAsync(null);
            await SettleAsync();
            Save(_window, "backup");
            page.CancelConfirmationCommand.Execute(null);
        }

        private async Task SnippetsAsync()
        {
            var window = new SnippetsWindow { DataContext = _shell.Appearance.CreateSnippets() };
            window.Show();
            var model = (MyDataAdministrator.Presentation.ViewModels.Snippets.SnippetsViewModel)window.DataContext!;
            await WaitAsync(() => model.Rows.Count > 0);
            model.Selected = model.Rows[0];
            await SettleAsync();
            Save(window, "snippets");
            window.Close();
        }

        private async Task PreferencesAsync()
        {
            _shell.NavigateCommand.Execute(_shell.Appearance);
            Pump();
            var preferences = _window.PreferencesDialog!;
            await SettleAsync();
            Save(preferences, "preferences");
            preferences.Close();
        }

        private async Task ShortcutsAsync()
        {
            var window = new ShortcutsWindow { DataContext = new ShortcutsViewModel(_shell) };
            window.Show();
            await SettleAsync();
            Save(window, "shortcuts");
            window.Close();
        }

        private async Task TransferAsync()
        {
            await OpenConnectionAsync("Demo 3");
            var page = (TransferViewModel)_shell.TransferPage;
            var source = page.Connections.Single(w => w.Profile.Name == Connection);
            await _shell.ShowBatchTransferAsync(source, null);
            var batch = page.Batch;
            await SettleAsync();
            await batch.AnalyzeCommand.ExecuteAsync(null);
            await SettleAsync();
            Assert.True(batch.HasPendingConfirmation, batch.Status);
            Save(_window, "transfer");
            await page.Connections.Single(w => w.Profile.Name == "Demo 3").ConfirmCloseSessionCommand.ExecuteAsync(null);
        }

        private async Task CompareAsync()
        {
            await OpenConnectionAsync("Demo 2");
            var page = (CompareViewModel)_shell.ComparePage;
            _shell.NavigateCommand.Execute(page);
            await _shell.LastNavigation;
            await page.OnNavigatedToAsync();
            page.Desired = page.Sources.Single(s => s.Workspace?.Profile.Name == Connection);
            page.Current = page.Sources.Single(s => s.Workspace?.Profile.Name == "Demo 2");
            await page.CompareCommand.ExecuteAsync(null);
            await SettleAsync();
            Assert.NotEmpty(page.Groups);
            Save(_window, "compare-schema");
        }

        private static void Light()
        {
            if (Avalonia.Application.Current is { } application)
            {
                application.RequestedThemeVariant = ThemeVariant.Light;
            }
        }

        private void Save(Window window, string id)
        {
            Light();
            // Twice the pixels of the window, which the manual shows at half size.
            window.SetRenderScaling(2);
            Pump();
            using var frame = window.CaptureRenderedFrame();
#pragma warning disable CS0618 // The encoder-options overload adds nothing for a PNG snapshot.
            frame!.Save(Path.Combine(folder, id + ".png"));
#pragma warning restore CS0618
        }

        private static T Find<T>(Window window, string name)
            where T : Control =>
            window.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
                ?? throw new InvalidOperationException($"Control '{name}' not found.");

        private static void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        // Layout, background reads and short animations take a few frames to arrive.
        private static async Task SettleAsync(int milliseconds = 400)
        {
            for (var elapsed = 0; elapsed < milliseconds; elapsed += 50)
            {
                Pump();
                await Task.Delay(50, Ct);
            }

            Pump();
        }

        private static async Task WaitAsync(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (!condition())
            {
                Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the UI.");
                Pump();
                await Task.Delay(20, Ct);
            }
        }
    }
}
