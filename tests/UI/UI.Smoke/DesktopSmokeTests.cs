using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Search;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Aggregation;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.Desktop;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;
using MyDataAdministrator.Presentation.Controls.Diagram;
using MyDataAdministrator.Presentation.Controls.Editor;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Compare;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.TableDesigner;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>
/// Smoke tests of the real desktop composition rendered headless (Windows and Linux in CI): the
/// first vertical flow through the actual views. Set MDA_SMOKE_SCREENSHOTS to a folder to keep
/// a PNG of each step.
/// </summary>
public sealed partial class DesktopSmokeTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-smoke", Guid.NewGuid().ToString("N"));
    private IHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string TargetPath => Path.Combine(_directory, "loja.db");

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        await using (var connection = new SqliteConnection($"Data Source={TargetPath};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE clientes (id INTEGER PRIMARY KEY, nome TEXT NOT NULL, cidade TEXT);
                CREATE INDEX ix_clientes_cidade ON clientes (cidade);
                INSERT INTO clientes (nome, cidade) VALUES ('Ana', 'Recife'), ('Bruno', 'Curitiba'), ('Carla', NULL);
                CREATE VIEW v_clientes AS SELECT nome FROM clientes;
                """;
            await command.ExecuteNonQueryAsync(Ct);
        }

        _host = DesktopHost.Build([], new AppPaths(Path.Combine(_directory, "data")));
        await _host.StartAsync(Ct);
        await using var scope = _host.Services.CreateAsyncScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct)).IsSuccess);
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync(CancellationToken.None);
        if (_host is IAsyncDisposable disposable)
        {
            await disposable.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();
        try
        {
            // Objects of Git are read-only on Windows.
            foreach (var file in new DirectoryInfo(_directory).EnumerateFiles("*", SearchOption.AllDirectories).Where(f => f.IsReadOnly))
            {
                file.IsReadOnly = false;
            }

            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException ex)
        {
            TestContext.Current.SendDiagnosticMessage($"Could not delete {_directory}: {ex.Message}");
        }
    }

    [Fact]
    public Task Navigate_WithAnotherTabOpen_OpensTheChosenPageAtTheFirstClick() => HeadlessSession.Current.Dispatch(
        () =>
        {
            var window = Show();
            var shell = (ShellViewModel)window.DataContext!;

            // A tab in use stays; the one only looked at closes when another page opens.
            shell.NavigateCommand.Execute(shell.BackupPage);
            Pump();
            shell.MarkPageUsed();
            shell.NavigateCommand.Execute(shell.QueriesPage);
            Pump();
            shell.NavigateCommand.Execute(shell.HistoryPage);
            Pump();

            Assert.Same(shell.HistoryPage, shell.CurrentPage);
            Assert.Equal([shell.BackupPage, shell.HistoryPage], shell.OpenTabs);
            Assert.Same(shell.HistoryPage, window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStrip>().Single(t => t.Name == "Tabs").SelectedItem);
            window.Close();
            return Task.FromResult(true);
        }, Ct);

    [Fact]
    public Task MainWindow_OpensEmptyBesideTheExplorerAndShowsEveryPage() => HeadlessSession.Current.Dispatch<object?>(
        async () =>
        {
            var window = Show();
            Snapshot(window, "01-home");

            var explorer = window.GetVisualDescendants().OfType<ConnectionTreeView>().Single();
            Assert.True(explorer.IsEffectivelyVisible);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<ConnectView>(), _ => true);

            var shell = (ShellViewModel)window.DataContext!;
            shell.NavigateCommand.Execute(shell.HistoryPage);
            Pump();
            Assert.Contains(window.GetVisualDescendants().OfType<QueryHistoryView>(), _ => true);
            Snapshot(window, "01b-history");
            shell.NavigateCommand.Execute(shell.ModelPage);
            Pump();
            Assert.Contains(window.GetVisualDescendants().OfType<ModelView>(), _ => true);
            Snapshot(window, "01c-model");
            shell.NavigateCommand.Execute(shell.ComparePage);
            Pump();
            Snapshot(window, "01d-compare");
            var notice = window.GetVisualDescendants().OfType<NoticeBox>().Single(n => n.IsEffectivelyVisible);
            Assert.Equal(NoticeBox.BandHeight, notice.Bounds.Height);
            var help = notice.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == "NoticeHelp");
            help.Flyout!.ShowAt(help);
            Pump();
            Snapshot(window, "01d2-compare-explained");
            help.Flyout.Hide();
            ((CompareViewModel)shell.ComparePage).Groups.Add(new CompareGroupViewModel("Resultados",
            [
                new CompareLineViewModel("tipo sem equivalente", CompareSeverity.Severe),
                new CompareLineViewModel("atributos que seriam perdidos", CompareSeverity.Medium),
                new CompareLineViewModel("tabela que será criada", CompareSeverity.Notice),
            ]));
            Pump();
            Snapshot(window, "01d3-compare-severities");
            ((CompareViewModel)shell.ComparePage).Groups.Clear();
            shell.NavigateCommand.Execute(shell.MonitorPage);
            Pump();
            Snapshot(window, "01e-sessions");
            foreach (var (name, page) in new[]
            {
                ("01j-audit", shell.AuditPage), ("01k-transfer", shell.TransferPage), ("01l-metrics", shell.MetricsPage),
                ("01m-queries", shell.QueriesPage), ("01n-alerts", shell.AlertsPage), ("01o-backup", shell.BackupPage),
                ("01q-ai", shell.AiPage),
            })
            {
                shell.NavigateCommand.Execute(page);
                Pump();
                Snapshot(window, name);
            }
            shell.NavigateCommand.Execute(shell.ConnectPage);
            Pump();
            Assert.Contains(window.GetVisualDescendants().OfType<ConnectView>(), _ => true);
            Snapshot(window, "01f-connect");
            shell.NavigateCommand.Execute(shell.Appearance);
            Pump();
            var preferences = ((MainWindow)window).PreferencesDialog!;
            Assert.Contains(preferences.GetVisualDescendants().OfType<PreferencesView>(), _ => true);
            Assert.DoesNotContain(shell.Appearance, shell.OpenTabs);
            Snapshot(preferences, "01g-preferences");

            var snippets = new SnippetsWindow { DataContext = shell.Appearance.CreateSnippets() };
            snippets.Show();
            var model = (MyDataAdministrator.Presentation.ViewModels.Snippets.SnippetsViewModel)snippets.DataContext!;
            await WaitUntilAsync(() => model.Rows.Count > 0);
            (model.Abbreviation, model.Description, model.Body) = ("vendas", "Vendas do dia", "SELECT *\nFROM vendas\nWHERE dia = ${dia};");
            await model.SaveCommand.ExecuteAsync(null);
            Assert.False(model.StatusIsError, model.Status);
            Pump();
            Assert.Equal("vendas", model.Selected?.Abbreviation);
            Snapshot(snippets, "01g2-snippets");
            snippets.Close();
            preferences.Close();
            window.Close();

            var about = new AboutWindow { DataContext = shell.About };
            about.Show();
            Pump();
            Snapshot(about, "01h-about");
            about.Close();
            var shortcuts = new ShortcutsWindow { DataContext = new MyDataAdministrator.Presentation.ViewModels.Pages.ShortcutsViewModel(shell) };
            shortcuts.Show();
            Pump();
            Snapshot(shortcuts, "01i-shortcuts");
            shortcuts.Close();
            foreach (var hasNewVersion in new[] { false, true })
            {
                var update = new MyDataAdministrator.Presentation.Controls.Services.UpdateWindow(hasNewVersion);
                update.Show();
                Pump();
                Assert.Equal(hasNewVersion, update.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "UpdateDownload"));
                Snapshot(update, hasNewVersion ? "01j2-new-version" : "01j1-up-to-date");
                update.Close();
            }

            return null;
        },
        Ct);

    [Fact]
    public Task AShortcutTheUserChose_RunsItsFunctionAndShowsInTheMenu() => HeadlessSession.Current.Dispatch(
        async Task<bool> () =>
        {
            var window = Show();
            var shell = (ShellViewModel)window.DataContext!;
            var shortcuts = new ShortcutsViewModel(shell);
            var row = shortcuts.Groups.SelectMany(g => g.Items).Single(r => r.Id == "pageModel");
            shortcuts.Capture(row);
            await shortcuts.AssignAsync("Ctrl+K");
            Pump();

            Assert.Equal(new KeyGesture(Key.K, KeyModifiers.Control), Find<Menu>(window, "MainMenu").Items.OfType<MenuItem>()
                .Single(m => m.Name == "ToolsMenu").Items.OfType<MenuItem>().Single(m => m.Name == "MenuModelPage").InputGesture);
            window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
            Pump();
            Assert.Same(shell.ModelPage, shell.CurrentPage);

            await shortcuts.RestoreDefaultsCommand.ExecuteAsync(null);
            window.Close();
            return true;
        },
        Ct);

    [Fact]
    public Task ErDiagram_DrawsSelectsAndExportsPng() => HeadlessSession.Current.Dispatch(
        () =>
        {
            var model = new MyDataAdministrator.Application.Abstractions.Schema.ErDiagramModel(
                [
                    new("a", "a", [new("PK id  integer", true)], 24, 24, 160, 44),
                    new("b", "b", [new("   x  text", false)], 280, 24, 160, 44),
                ],
                [new("b", "a", [new(280, 40, 184, 40)], null)],
                480,
                100);
            var control = new MyDataAdministrator.Presentation.Controls.Diagram.ErDiagramControl { Model = model };
            var window = new Window { Content = control, Width = 500, Height = 200 };
            window.Show();
            Pump();
            Snapshot(window, "diagram");
            control.SelectedId = "a";
            Pump();

            var png = new MyDataAdministrator.Presentation.Controls.Diagram.AvaloniaDiagramImageRenderer().RenderPng(model);

            Assert.Equal([0x89, 0x50, 0x4E, 0x47], png.Take(4));
            Assert.True(png.Length > 200);
            window.Close();
            return Task.CompletedTask;
        },
        Ct);

    [Fact]
    public Task SqlEditor_ExposesNameAndValueToAutomation() => HeadlessSession.Current.Dispatch(
        () =>
        {
            var document = new AvaloniaEditDocument();
            var host = new SqlEditorHost { Document = document, Hint = "hint" };
            var window = new Window { Content = host, Width = 600, Height = 300 };
            window.Show();
            Pump();
            Assert.Equal(SqlEditorMode.Highlighted, host.Mode);

            Type(window, host.FocusTarget!, "SELECT 1");
            Assert.Equal("SELECT 1", document.GetText());

            var peer = ControlAutomationPeer.CreatePeerForElement((Control)host.FocusTarget!);
            Assert.Equal("SQL", peer.GetName());
            Assert.Equal(AutomationControlType.Edit, peer.GetAutomationControlType());
            var value = peer.GetProvider<IValueProvider>()!;
            Assert.Equal("SELECT 1", value.Value);
            value.SetValue("SELECT 2");
            Assert.Equal("SELECT 2", document.GetText());
            window.Close();
        },
        Ct);

    [Fact]
    public Task SqlEditor_CtrlF_OpensTheTranslatedSearchPanel() => HeadlessSession.Current.Dispatch(
        () =>
        {
            var previous = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pt-BR");
                var document = new AvaloniaEditDocument();
                document.SetText("SELECT 1");
                var host = new SqlEditorHost { Document = document };
                var window = new Window { Content = host, Width = 600, Height = 300 };
                window.Show();
                Pump();

                // The package texts are replaced by the application resources (a package update that
                // moves the internal field makes this fail, instead of silently showing English).
                Assert.True(EditorLocalization.IsApplied);
                Assert.Equal(Strings.SearchFindNextText, SR.SearchFindNextText);
                Assert.Equal("Próximo (F3)", SR.SearchFindNextText);

                Type(window, host.FocusTarget!, string.Empty);
                window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, null);
                Pump();
                var panel = window.GetVisualDescendants().OfType<SearchPanel>().Single();
                Assert.True(panel.IsOpened);
                window.Close();
            }
            finally
            {
                CultureInfo.CurrentUICulture = previous;
            }
        },
        Ct);

    [Fact]
    public Task SqlEditor_LargeDocument_OpensWithoutHighlightingAndKeepsTheText() => HeadlessSession.Current.Dispatch(
        () =>
        {
            var document = new AvaloniaEditDocument();
            document.SetText(string.Concat(Enumerable.Repeat("SELECT 1; -- a line\n", 2000)));
            var host = new SqlEditorHost { Document = document, HighlightLimit = 10_000 };
            var window = new Window { Content = host, Width = 600, Height = 300 };
            window.Show();
            Pump();

            Assert.Equal(SqlEditorMode.Plain, host.Mode);
            Assert.Equal(40_000, document.Length);

            // Back under 80% of the limit: the colors return.
            document.SetText("SELECT 1");
            Pump();
            Assert.Equal(SqlEditorMode.Highlighted, host.Mode);

            // Crossing the limit while editing switches them off again.
            document.SetText(new string('x', 10_001));
            Pump();
            Assert.Equal(SqlEditorMode.Plain, host.Mode);
            window.Close();
        },
        Ct);

    [Fact]
    public Task SqlEditor_VeryLongLine_TurnsReadOnlyAndWrapped_AndComesBackWhenItShrinks() => HeadlessSession.Current.Dispatch(
        () =>
        {
            var document = new AvaloniaEditDocument();
            document.SetText("SELECT 1;");
            var host = new SqlEditorHost { Document = document, LongLineLimit = 1000 };
            var window = new Window { Content = host, Width = 600, Height = 300 };
            window.Show();
            Pump();
            var editor = host.GetVisualDescendants().OfType<TextEditor>().Single();
            Assert.False(host.IsLongLine);
            Assert.False(editor.IsReadOnly);

            // A long line among many short ones is enough; the text is kept.
            document.SetText("SELECT 1;\n" + new string('x', 1001) + "\nSELECT 2;");
            Pump();
            Assert.True(host.IsLongLine);
            Assert.True(editor.IsReadOnly);
            Assert.True(editor.WordWrap);
            Assert.Equal(9 + 1 + 1001 + 1 + 9, document.Length);

            // The notice offers the action only when a command is bound.
            var button = host.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, Strings.EditorBreakLines));
            Assert.False(button.IsVisible);
            host.BreakLongLinesCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { });
            Assert.True(button.IsVisible);

            // Well under the limit (80%): editing returns.
            document.SetText("SELECT 1;");
            Pump();
            Assert.False(host.IsLongLine);
            Assert.False(editor.IsReadOnly);
            Assert.False(editor.WordWrap);

            // Typing or pasting across the limit turns it read-only again.
            document.Replace(document.Length, 0, new string('y', 1001));
            Pump();
            Assert.True(host.IsLongLine);
            window.Close();
        },
        Ct);

    [Fact]
    public Task SqlEditor_FailingHighlighting_KeepsEditorWithoutColors() => HeadlessSession.Current.Dispatch(
        () =>
        {
            var document = new AvaloniaEditDocument();
            document.SetText("SELECT 1");
            var host = new SqlEditorHost { FaultInjector = mode => mode == SqlEditorMode.Highlighted };
            var window = new Window { Content = host, Width = 600, Height = 300 };
            window.Show();
            host.Document = document;
            Pump();

            Assert.Equal(SqlEditorMode.Plain, host.Mode);
            Assert.Equal("SELECT 1", document.GetText());
            window.Close();
        },
        Ct);

    [Fact]
    public Task SqlEditor_FailingEditor_FallsBackToTextBoxKeepingTheText() => HeadlessSession.Current.Dispatch(
        () =>
        {
            var document = new AvaloniaEditDocument();
            document.SetText("SELECT 1");
            var host = new SqlEditorHost { FaultInjector = mode => mode == SqlEditorMode.Plain };
            var window = new Window { Content = host, Width = 600, Height = 300 };
            window.Show();
            host.Document = document;
            Pump();

            Assert.Equal(SqlEditorMode.TextBox, host.Mode);
            var box = Assert.IsType<TextBox>(host.FocusTarget);
            Assert.Equal("SELECT 1", box.Text);

            box.CaretIndex = box.Text!.Length;
            Type(window, box, " -- x");
            Assert.Equal("SELECT 1 -- x", document.GetText());
            document.SetText("SELECT 2");
            Assert.Equal("SELECT 2", box.Text);
            window.Close();
        },
        Ct);

    [Fact]
    public async Task FirstVerticalFlow_ThroughTheViews()
    {
        // Func<Task<T>>, not an async lambda bound to Action: the dispatch must await the whole flow.
        var completed = await HeadlessSession.Current.Dispatch(RunFirstVerticalFlowAsync, Ct);
        Assert.True(completed);
    }

    private static int PlanNodes(IEnumerable<PlanNodeViewModel> steps) => steps.Sum(s => 1 + PlanNodes(s.Children));

    private async Task<bool> RunFirstVerticalFlowAsync()
    {
        {
            var window = Show();
            var shell = (ShellViewModel)window.DataContext!;

            // The new-connection form, opened as the menu does.
            var connections = shell.ConnectionsPage;
            shell.NewConnectionCommand.Execute(null);
            await WaitUntilAsync(() => connections.Editor is { Connectors.Count: > 0 });
            var editor = connections.Editor!;
            Pump();
            var dialog = ((MainWindow)window).ConnectionDialog!;
            var connectorBox = Find<ListBox>(dialog, "ConnectorBox");
            connectorBox.SelectedItem = editor.Connectors.Single(c => c.Value == "sqlite");
            Pump();
            Assert.Equal("sqlite", editor.SelectedConnector?.Value);
            Snapshot(dialog, "02-new-connection-type");

            // A server database has the SSL tab, in place of "Require TLS"; a file database does not.
            editor.SelectedConnector = editor.Connectors.Single(c => c.Value == "postgresql");
            Find<Button>(dialog, "NextButton").Command!.Execute(null);
            Pump();
            Assert.True(editor.ShowSsl);
            Assert.True(editor.ShowSslWarning); // The default of the connector does not validate the server either.
            Find<TabControl>(dialog, "EditorTabsControl").SelectedItem = Find<TabItem>(dialog, "SslTab");
            editor.SelectedSslMode = editor.SslModes.Single(m => m.Value == "require");
            Pump();
            Snapshot(dialog, "02b-ssl-tab");
            Find<Button>(dialog, "BackButton").Command!.Execute(null);
            editor.SelectedConnector = editor.Connectors.Single(c => c.Value == "sqlite");
            Assert.False(editor.ShowSsl);
            Find<TabControl>(dialog, "EditorTabsControl").SelectedIndex = 0;
            Find<Button>(dialog, "NextButton").Command!.Execute(null);
            Pump();
            Type(dialog, Find<TextBox>(dialog, "NameBox"), "Loja");
            Type(dialog, Find<TextBox>(dialog, "EndpointBox"), TargetPath);
            Assert.Equal("Loja", editor.Name);

            // The settings are tested before anything is saved.
            await editor.TestCommand.ExecuteAsync(null);
            Assert.False(editor.TestFailed, editor.TestResult);
            Assert.Empty(connections.Connections);
            Pump();
            Snapshot(dialog, "02-new-connection");

            await editor.SaveCommand.ExecuteAsync(null);
            Assert.Null(editor.Message);
            await WaitUntilAsync(() => connections.Connections.Count == 1);
            var item = connections.Connections[0];

            await item.TestCommand.ExecuteAsync(null);
            Assert.False(item.StatusIsError, item.Status);
            Pump();
            Snapshot(window, "03-connection-tested");

            // Edit the connection into a group (RF-MDA-001); the list shows the group header.
            await item.EditCommand.ExecuteAsync(null);
            await WaitUntilAsync(() => connections.Editor is { IsEditMode: true, Connectors.Count: > 0 });
            Pump();
            dialog = ((MainWindow)window).ConnectionDialog!;
            Find<TabControl>(dialog, "EditorTabsControl").SelectedIndex = 1;
            Pump();
            Type(dialog, Find<TextBox>(dialog, "GroupBox"), "Lojas");
            await connections.Editor!.SaveCommand.ExecuteAsync(null);
            await WaitUntilAsync(() => connections.Groups is [{ Header: "Lojas" }]);
            Pump();
            Assert.Contains(Find<TreeView>(window, "ObjectTree").GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Lojas");
            item = connections.Connections[0];

            // Open the session: the workspace becomes the current page and lists the schema.
            await item.OpenCommand.ExecuteAsync(null);
            var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
            await shell.LastNavigation;
            Pump();
            var main = Assert.Single(workspace.Objects);
            main.IsExpanded = true;
            await main.Loading;
            var table = main.Children.Single(c => c.Name == "clientes");
            table.IsExpanded = true;
            await table.Loading;

            // The explorer shows the same nodes, in folders, under the connection.
            var connectionNode = shell.Explorer.Items.OfType<ConnectionFolderViewModel>().Single().Items[0];
            Assert.True(connectionNode.IsConnected);
            connectionNode.IsExpanded = true;
            Pump();
            connectionNode.Children.OfType<MetadataFolderViewModel>().Single(f => f.Name == Strings.FolderTables).IsExpanded = true;
            Pump();
            var tree = Find<TreeView>(window, "ObjectTree");
            Assert.Contains(tree.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "cidade");

            // A connection dragged onto another group moves there and stays connected.
            var home = shell.Explorer.Items.OfType<ConnectionFolderViewModel>().Single().Name;
            await shell.Explorer.CreateGroupAsync("Arquivo morto");
            foreach (var (destination, shot) in new[] { ("Arquivo morto", "04a-dragging"), (home, null) })
            {
                await WaitUntilAsync(() => tree.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == connectionNode.Name)
                    && tree.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == destination));
                Pump();
                var line = tree.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == connectionNode.Name);
                var onto = tree.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == destination);
                var from = line.TranslatePoint(new Point(line.Bounds.Width / 2, line.Bounds.Height / 2), window)!.Value;
                var to = onto.TranslatePoint(new Point(onto.Bounds.Width / 2, onto.Bounds.Height / 2), window)!.Value;
                window.MouseDown(from, MouseButton.Left);
                window.MouseMove(to, RawInputModifiers.LeftMouseButton);
                Pump();
                Assert.True(shell.Explorer.Items.OfType<ConnectionFolderViewModel>().Single(f => f.Name == destination).IsDropTarget);
                if (shot is not null)
                {
                    Snapshot(window, shot);
                }

                window.MouseUp(to, MouseButton.Left);
                await WaitUntilAsync(() => shell.Explorer.Items.OfType<ConnectionFolderViewModel>().Any(f => f.Name == destination && f.Items.Count == 1));
                Assert.True(connectionNode.IsConnected);
            }

            // The tree draws the rebuilt lines on a later layout pass.
            Border? DrawnGroup() => window.GetVisualDescendants().OfType<Border>()
                .FirstOrDefault(b => b.ContextMenu is not null && b.DataContext is ConnectionFolderViewModel { Name: "Arquivo morto", CanDelete: true } folder
                    && shell.Explorer.Items.Contains(folder));
            await WaitUntilAsync(() => DrawnGroup() is not null);
            var groupLine = DrawnGroup()!;
            groupLine.RaiseEvent(new ContextRequestedEventArgs());
            Pump();
            Snapshot(window, "04b-group-menu");
            groupLine.ContextMenu!.Close();
            await shell.Explorer.DeleteGroupAsync("Arquivo morto");
            Pump();
            Assert.Single(shell.Explorer.Items.OfType<ConnectionFolderViewModel>());

            var prompt = new TextPromptWindow(Strings.GroupCreate, Strings.GroupName, home, n => shell.Explorer.GroupNameProblem(n));
            prompt.Show();
            Pump();
            var area = prompt.Screens.Primary!.WorkingArea;
            Assert.Equal(WindowCentering.Corner(area, PixelSize.FromSize(prompt.FrameSize ?? prompt.ClientSize, prompt.Screens.Primary.Scaling)), prompt.Position);
            Snapshot(prompt, "04c-group-name");
            prompt.Close();

            // Closing the last editor leaves the area empty; a new one only comes when asked for.
            Pump();
            workspace.CloseTabCommand.Execute(null);
            Pump();
            Assert.Empty(workspace.Tabs);
            Assert.True(Find<TextBlock>(window, "NoEditorText").IsEffectivelyVisible);
            Snapshot(window, "04d-no-editor");
            workspace.NewTabCommand.Execute(null);
            Pump();

            var manager = new GroupManagerWindow(shell.Explorer);
            manager.Show();
            Pump();
            Snapshot(manager, "04e-manage-groups");
            manager.Close();

            // F5 on the connection reads its objects again; in the editor it keeps running the script.
            var previous = shell.Explorer.SelectedItem;
            shell.Explorer.SelectedItem = shell.Explorer.Items.OfType<ConnectionFolderViewModel>()
                .SelectMany(f => f.Items).OfType<ConnectionNodeViewModel>().Single(n => n.IsConnected);
            var oldRoot = workspace.Objects[0];
            Pump();
            Assert.True(Find<TreeView>(window, "ObjectTree").GetVisualDescendants().OfType<TreeViewItem>().First(i => ReferenceEquals(i.DataContext, shell.Explorer.SelectedItem)).Focus());
            window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            await WaitUntilAsync(() => workspace.Objects.Count > 0 && !ReferenceEquals(workspace.Objects[0], oldRoot));
            shell.Explorer.SelectedItem = previous;

            // The model of the open database: warnings start minimized and the summary stays beside the status.
            shell.NavigateCommand.Execute(shell.ModelPage);
            Pump();
            await ((MyDataAdministrator.Presentation.ViewModels.Model.ModelViewModel)shell.ModelPage).ReadCommand.ExecuteAsync(null);
            Pump();
            Snapshot(window, "04f-model-loaded");
            var modelTree = window.GetVisualDescendants().OfType<TreeView>().Single(t => t.Name == "ModelTree");
            modelTree.GetVisualDescendants().OfType<TreeViewItem>().First().IsExpanded = true;
            Snapshot(window, "04f1-model-tree");
            var modelPage = (MyDataAdministrator.Presentation.ViewModels.Model.ModelViewModel)shell.ModelPage;
            modelPage.SelectedScriptTarget = modelPage.ScriptTargets.Single(t => t.Value == "sqlite");
            modelPage.GenerateScriptCommand.Execute(null);
            await WaitUntilAsync(() => modelPage.HasScript);
            Snapshot(window, "04f2-model-ddl");
            var preview = ScriptWindow.Create(modelPage.ScriptTitle, modelPage.ScriptText, modelPage.ScriptNotes);
            preview.Show();
            Snapshot(preview, "04f3-ddl-full-screen");
            preview.Close();
            var full = new DiagramWindow { DataContext = shell.ModelPage };
            full.Show();
            Pump();
            Snapshot(full, "04g-diagram-full-screen");
            full.Close();
            shell.Explorer.OpenEditorCommand.Execute(shell.Explorer.Items.OfType<ConnectionFolderViewModel>()
                .SelectMany(f => f.Items).OfType<ConnectionNodeViewModel>().Single(n => n.IsConnected));
            Pump();

            // Type SQL in the editor and run it with Ctrl+Enter.
            var sql = Find<SqlEditorHost>(window, "SqlEditorHost");
            Assert.Equal(SqlEditorMode.Highlighted, sql.Mode);
            Type(window, sql.FocusTarget!, "SELECT id, nome, cidade FROM clientes ORDER BY id");
            Assert.Equal("SELECT id, nome, cidade FROM clientes ORDER BY id", workspace.Document.GetText());

            window.KeyPress(Key.Enter, RawInputModifiers.Control, PhysicalKey.Enter, null);
            await WaitUntilAsync(() => workspace.Results.Count == 1 && !workspace.IsRunning);
            Assert.False(workspace.StatusIsError, workspace.Status);
            Pump();
            var rows = Find<DataGrid>(window, "Grid");
            Assert.Equal(3, rows.ItemsSource!.Cast<object>().Count());
            await WaitUntilAsync(() => rows.GetVisualDescendants().OfType<DataGridRow>().Count() == 3);
            var cells = rows.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains("Ana", cells);
            Assert.Contains("NULL", cells);

            // A double click on a cell edits it in the value panel; saving writes to the database and reads again (ADR-MDA-057).
            var result = workspace.Results[0];
            await WaitUntilAsync(() => result.CanEditRows);
            foreach (var (from, to) in new[] { ("Bruno", "Beto"), ("Beto", "Bruno") })
            {
                Pump();
                var cell = rows.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == from);
                var center = cell.TranslatePoint(new Point(cell.Bounds.Width / 2, cell.Bounds.Height / 2), window)!.Value;
                for (var click = 0; click < 2; click++)
                {
                    window.MouseDown(center, MouseButton.Left);
                    window.MouseUp(center, MouseButton.Left);
                }

                Pump();
                var value = Find<TextBox>(window, "ValueBox");
                Assert.True(value.IsKeyboardFocusWithin);
                Assert.Equal(from, value.Text);
                value.Text = to;
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Pump();
                Assert.True(result.HasPendingChanges);
                await result.Editor!.SaveCommand.ExecuteAsync(null);
                await WaitUntilAsync(() => !result.HasPendingChanges && result.Rows.Any(r => r.Cells.Contains(to)));
            }

            sql.FocusTarget!.Focus();
            Pump();

            // Ctrl+Shift+U writes a new UUID where the cursor is.
            var before = workspace.Document.GetText();
            window.KeyPress(Key.U, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.U, null);
            Pump();
            Assert.Matches("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", workspace.Document.GetText());
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, null);
            Pump();
            Assert.Equal(before, workspace.Document.GetText());

            // Ctrl+F6 cycles explorer -> editor -> results and back (Ctrl+Shift+F6 goes the other way).
            window.KeyPress(Key.F6, RawInputModifiers.Control, PhysicalKey.F6, null);
            Pump();
            Assert.True(Find<TabControl>(window, "ResultTabs").IsKeyboardFocusWithin);
            window.KeyPress(Key.F6, RawInputModifiers.Control, PhysicalKey.F6, null);
            Pump();
            Assert.True(Find<TreeView>(window, "ObjectTree").IsKeyboardFocusWithin);
            window.KeyPress(Key.F6, RawInputModifiers.Control, PhysicalKey.F6, null);
            Pump();
            Assert.True(sql.IsKeyboardFocusWithin);
            window.KeyPress(Key.F6, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F6, null);
            Pump();
            Assert.True(Find<TreeView>(window, "ObjectTree").IsKeyboardFocusWithin);
            window.KeyPress(Key.F6, RawInputModifiers.Control, PhysicalKey.F6, null);
            Pump();
            Assert.True(sql.IsKeyboardFocusWithin);
            Snapshot(window, "05-query-results");

            // A template: the abbreviation and Tab write the command, Tab goes on from the field (RF-MDA-021).
            var script = workspace.Document.GetText();
            window.KeyPress(Key.End, RawInputModifiers.Control, PhysicalKey.End, null);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            window.KeyTextInput("sel");
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            Pump();
            Assert.Contains("FROM tabela", workspace.Document.GetText(), StringComparison.Ordinal);
            window.KeyTextInput("cliente");
            Pump();
            Snapshot(window, "05-snippet");

            // Parameters and variables are asked before the script runs, and SQLite receives them (ADR-MDA-067).
            var withFields = workspace.Document.GetText();
            workspace.Document.SetText("SELECT :qtd + 1 AS v FROM ${tabela} LIMIT 1");
            workspace.AskValues = values =>
            {
                values.Fields[0].Type = values.Fields[0].Types.Single(t => t.Value == ScriptValueType.Number);
                values.Fields[0].Text = "41";
                values.Fields[1].Text = "clientes";
                var dialog = new ScriptValuesWindow { DataContext = values };
                dialog.Show();
                Pump();
                Assert.Contains("FROM clientes", values.Preview, StringComparison.Ordinal);
                Snapshot(dialog, "05-script-values");
                var accepted = false;
                values.Closed += (_, run) => accepted = run;
                values.RunCommand.Execute(null);
                return Task.FromResult(accepted);
            };
            await workspace.ExecuteCommand.ExecuteAsync(false);
            Pump();
            Assert.Equal("42", Assert.Single(workspace.SelectedResult!.Rows).Cells[0]);
            Assert.False(workspace.SelectedResult.CanExport);
            workspace.Document.SetText(withFields);
            // The dialog of the test took the focus; a real modal window gives it back by itself.
            window.Activate();
            Find<SqlEditorHost>(window, "SqlEditorHost").FocusTarget!.Focus();
            Pump();

            // The estimated plan of the statement under the caret, in a result tab of its own (RF-MDA-052).
            var scriptText = workspace.Document.GetText();
            workspace.Document.SetText("SELECT * FROM clientes a JOIN clientes b ON a.rowid = b.rowid ORDER BY a.nome");
            await workspace.ExplainCommand.ExecuteAsync(null);
            Pump();
            var planTab = workspace.SelectedResult!;
            Assert.True(planTab.IsPlan, workspace.ActiveTab.Status);
            Assert.True(planTab.Plan!.HasTree, planTab.Plan.Raw);
            Assert.NotEmpty(Find<TreeView>(window, "PlanTree").GetVisualDescendants().OfType<TreeViewItem>());
            Snapshot(window, "05-plan");

            // The boxes, then another plan compared with this one (stages 5 and 6).
            var first = planTab.Plan!;
            first.ShowGraph = true;
            Pump();
            Assert.Equal(PlanNodes(first.Roots), Find<PlanGraphControl>(window, "PlanGraph").Boxes.Count);
            Snapshot(window, "05-plan-graph");
            first.KeepCommand.Execute(null);
            workspace.Document.SetText("SELECT * FROM clientes a ORDER BY a.nome");
            await workspace.ExplainCommand.ExecuteAsync(null);
            Pump();
            var second = workspace.SelectedResult!.Plan!;
            second.CompareCommand.Execute(null);
            Pump();
            Assert.Contains(second.Differences, d => d.Change == PlanChange.Removed);
            Snapshot(window, "05-plan-compare");
            workspace.SelectedResult.CloseTab!.Execute(null);
            planTab.CloseTab!.Execute(null);
            workspace.Document.SetText(scriptText);
            Pump();
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            Pump();
            Assert.Contains("FROM cliente\nLIMIT 100;", workspace.Document.GetText().ReplaceLineEndings("\n"), StringComparison.Ordinal);
            workspace.Document.Replace(0, workspace.Document.GetText().Length, script);
            Pump();

            // Ctrl+Space offers the same template, first when the abbreviation is complete.
            window.KeyPress(Key.End, RawInputModifiers.Control, PhysicalKey.End, null);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            window.KeyTextInput("sel");
            var suggestions = (await workspace.GetCompletionAsync(Ct))!.Items;
            Assert.Equal("sel", suggestions[0].Snippet?.Abbreviation);
            workspace.Document.Replace(0, workspace.Document.GetText().Length, script);
            Pump();

            var tablesLine = window.GetVisualDescendants().OfType<StackPanel>().First(s => s.ContextMenu is not null && s.DataContext is TablesFolderViewModel);
            tablesLine.RaiseEvent(new ContextRequestedEventArgs());
            Pump();
            Assert.True(tablesLine.ContextMenu!.IsOpen);
            Snapshot(window, "05a-tables-menu");
            tablesLine.ContextMenu.Close();
            Pump();
            var folder = (TablesFolderViewModel)tablesLine.DataContext!;
            var choices = shell.Explorer.TableChoices(folder);
            choices[0].IsShown = false;
            shell.Explorer.ShowTables(folder, choices);
            Pump();
            Assert.True(folder.IsFiltered);
            Snapshot(window, "05a2-tables-filtered");
            shell.Explorer.ShowAllTables(folder);
            Pump();
            Assert.False(folder.IsFiltered);

            // New table, drawn on the screen and created after the confirmation (ADR-MDA-060).
            await shell.NewTableCommand.ExecuteAsync(null);
            Pump();
            var designer = Assert.IsType<TableDesignerViewModel>(shell.CurrentPage);
            await designer.Loading;
            var key = designer.DraftColumn(isNew: true);
            (key.Name, key.PrimaryKey, key.AutoIncrement, key.NotNull) = ("id", true, true, true);
            designer.ApplyColumn(key, isNew: true);
            designer.TableName = "pedidos";
            Pump();
            Snapshot(window, "05b-new-table");
            var name = designer.DraftColumn(isNew: true);
            name.Name = "cliente";
            designer.ApplyColumn(name, isNew: true);
            designer.SelectedTab = 3;
            designer.AddItem();
            await designer.Loading;
            Pump();
            Assert.Equal("ix_pedidos_cliente", designer.Indexes[0].Name);
            Assert.Contains("CREATE INDEX", designer.Ddl, StringComparison.Ordinal);
            Snapshot(window, "05b2-new-table-index");
            designer.SelectedTab = 1;
            designer.AddItem();
            Pump();
            Snapshot(window, "05b3-new-table-key");
            designer.Keys.Clear();
            var columnWindow = new ColumnWindow(designer.DraftColumn(isNew: false), designer);
            columnWindow.Show();
            Pump();
            Snapshot(columnWindow, "05c-new-column");
            columnWindow.Close();
            designer.SelectedTab = 7;
            designer.AddVirtualCommand.Execute(designer.VirtualColumns);
            designer.AddVirtualCommand.Execute(designer.VirtualForeignKeys);
            Pump();
            Snapshot(window, "05d-new-table-virtual");
            await designer.SaveCommand.ExecuteAsync(null);
            Pump();
            Assert.True(designer.IsConfirming, designer.Status);
            Assert.Contains("CREATE TABLE", designer.Ddl, StringComparison.Ordinal);
            Snapshot(window, "05e-new-table-confirm");
            await designer.ConfirmCommand.ExecuteAsync(null);
            Pump();
            Assert.True(designer.IsCreated, designer.Status);
            var tables = shell.Explorer.Items.OfType<ConnectionFolderViewModel>().SelectMany(f => f.Items).First().Children
                .OfType<MetadataFolderViewModel>().First(f => f.TablesOf is not null);
            Assert.Contains(tables.Items.OfType<MetadataNodeViewModel>(), n => n.Name == "pedidos");
            shell.CloseTabCommand.Execute(designer);
            shell.NavigateCommand.Execute(workspace);
            Pump();

            // The menus of a table and of its folders (ADR-MDA-062).
            var created = tables.Items.OfType<MetadataNodeViewModel>().First(n => n.Name == "pedidos");
            tables.IsExpanded = true;
            created.IsExpanded = true;
            await created.Loading;
            Pump();
            var tableLine = window.GetVisualDescendants().OfType<StackPanel>().First(s => s.ContextMenu is not null && ReferenceEquals(s.DataContext, created));
            tableLine.RaiseEvent(new ContextRequestedEventArgs());
            Pump();
            Snapshot(window, "05f-table-menu");
            tableLine.ContextMenu!.Close();
            var columnsLine = window.GetVisualDescendants().OfType<StackPanel>().First(s => s.ContextMenu is not null
                && s.DataContext is MetadataFolderViewModel { Kind: FolderKind.Columns } f && ReferenceEquals(f.Parent, created));
            columnsLine.RaiseEvent(new ContextRequestedEventArgs());
            Pump();
            Snapshot(window, "05g-columns-menu");
            columnsLine.ContextMenu!.Close();
            Pump();

            foreach (var kind in Enum.GetValues<SqlTemplateKind>())
            {
                var tabsBefore = workspace.Tabs.Count;
                await workspace.GenerateSqlAsync(created, kind);
                Assert.True(workspace.Tabs.Count == tabsBefore + 1, $"{kind}: {workspace.ActiveTab.Status}");
            }

            await workspace.GenerateSqlAsync(created, null);
            Assert.Contains("CREATE TABLE", workspace.Document.GetText(), StringComparison.Ordinal);

            await shell.ShowTableEditorAsync(created, TableDesignerViewModel.ColumnsTab);
            var additions = Assert.IsType<TableDesignerViewModel>(shell.CurrentPage);
            await additions.Loading;
            var extra = additions.DraftColumn(isNew: true);
            extra.Name = "observacao";
            additions.ApplyColumn(extra, isNew: true);
            await additions.SaveCommand.ExecuteAsync(null);
            Pump();
            Assert.True(additions.IsConfirming, additions.Status);
            Assert.Contains("ADD COLUMN", additions.Ddl, StringComparison.Ordinal);
            Snapshot(window, "05h-add-column");
            await additions.ConfirmCommand.ExecuteAsync(null);
            Pump();
            Assert.True(additions.IsCreated, additions.Status);
            shell.CloseTabCommand.Execute(additions);
            shell.NavigateCommand.Execute(workspace);
            Pump();

            // The screen starts with what the table has, and only what changes becomes a command.
            await shell.ShowTableEditorAsync(created, TableDesignerViewModel.ColumnsTab);
            var edit = Assert.IsType<TableDesignerViewModel>(shell.CurrentPage);
            Assert.Equal(["id", "cliente", "observacao"], edit.Columns.Select(c => c.Name));
            Assert.Equal("ix_pedidos_cliente", Assert.Single(edit.Indexes).Name);
            await edit.SaveCommand.ExecuteAsync(null);
            Assert.False(edit.IsConfirming);
            Assert.Contains(Strings.DesignerNothingChanged, edit.Status, StringComparison.Ordinal);

            edit.SelectedColumn = edit.Columns[1];
            var renamed = edit.DraftColumn(isNew: false);
            renamed.Name = "comprador";
            edit.ApplyColumn(renamed, isNew: false);
            edit.SelectedColumn = edit.Columns[2];
            edit.RemoveCommand.Execute(null);
            await edit.SaveCommand.ExecuteAsync(null);
            Pump();
            Assert.True(edit.IsConfirming, edit.Status);
            Assert.Contains("DROP COLUMN \"observacao\"", edit.Ddl, StringComparison.Ordinal);
            Assert.Contains("RENAME COLUMN \"cliente\" TO \"comprador\"", edit.Ddl, StringComparison.Ordinal);
            Assert.DoesNotContain("INDEX", edit.Ddl, StringComparison.Ordinal);
            Snapshot(window, "05h2-edit-table");
            await edit.ConfirmCommand.ExecuteAsync(null);
            Pump();
            Assert.True(edit.IsCreated, edit.Status);
            edit.SelectedTab = 2;
            Pump();
            Snapshot(window, "05h2b-edit-table-empty");
            shell.CloseTabCommand.Execute(edit);
            shell.NavigateCommand.Execute(workspace);
            Pump();

            workspace.SelectedNode = created;
            workspace.RenameTableCommand.Execute(null);
            Assert.Equal("pedidos", workspace.Admin!.Name);
            Assert.False(workspace.Admin.PreviewCommand.CanExecute(null));
            Assert.False(workspace.Admin.RunDirectCommand.CanExecute(null));
            workspace.Admin.Name = "compras";
            Assert.True(workspace.Admin.RunDirectCommand.CanExecute(null));
            var admin = new AdminActionWindow { DataContext = workspace.Admin };
            admin.Show();
            Pump();
            Snapshot(admin, "05h3-rename-window");
            admin.Close();
            workspace.Admin!.CloseCommand.Execute(null);
            workspace.DropTableCommand.Execute(null);
            for (var wait = 0; wait < 100 && workspace.Admin?.Confirmation is null; wait++)
            {
                await Task.Delay(50);
                Pump();
            }

            var drop = new AdminActionWindow { DataContext = workspace.Admin };
            drop.Show();
            Pump();
            Snapshot(drop, "05h4-drop-window");
            drop.Close();
            workspace.Admin!.CancelRunCommand.Execute(null);
            Assert.Null(workspace.Admin);

            shell.Explorer.CopiedTable = created;
            Assert.True(shell.Explorer.CanPasteOn(created));
            var paste = (await shell.Explorer.PreparePasteAsync())!;
            paste.WithData = true;
            await paste.PreviewAsync();
            Assert.True(paste.CanPaste, paste.Status);
            var pasteWindow = new PasteTableWindow { DataContext = paste };
            pasteWindow.Show();
            Pump();
            Snapshot(pasteWindow, "05i-paste-table");
            pasteWindow.Close();
            Assert.True(await paste.PasteAsync(), paste.Status);
            Pump();
            Assert.Contains(tables.Parent!.Children, n => n.Name == "pedidos_copy");

            // Close the session: the typed text is unsaved, so it asks first; then back to the connections page.
            await workspace.CloseCommand.ExecuteAsync(null);
            Pump();
            Assert.True(workspace.HasPendingSessionClose);
            Snapshot(window, "06-close-confirmation");
            await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
            Pump();
            Assert.Same(shell.Empty, shell.CurrentPage);
            Assert.DoesNotContain(workspace, shell.NavigationItems);
            window.Close();
            return true;
        }
    }

    private Window Show()
    {
        var window = new MainWindow { DataContext = _host.Services.GetRequiredService<ShellViewModel>(), Width = 1280, Height = 800 };
        window.Show();
        Pump();
        return window;
    }

    [Fact]
    public async Task CatalogFolders_ShowAnObject_AndASavedTaskOpensInTheEditor()
    {
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            Assert.True((await scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>().ExecuteAsync(
                new CreateConnectionRequest("loja", "sqlite", "Local", "None", TargetPath, null, null, null, false, false, 15), Ct)).IsSuccess);
        }

        await HeadlessSession.Current.Dispatch(
            async Task<bool> () =>
            {
                var window = Show();
                var shell = (ShellViewModel)window.DataContext!;
                await shell.ConnectPage.OnNavigatedToAsync();
                await shell.ConnectionsPage.Connections[0].OpenCommand.ExecuteAsync(null);
                var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
                await shell.LastNavigation;
                var tree = (ConnectionTreeViewModel)window.GetVisualDescendants().OfType<ConnectionTreeView>().Single().DataContext!;
                await tree.LoadHiddenAsync();

                var (_, after) = tree.CatalogNodes(workspace);
                var information = Assert.Single(after.OfType<CatalogGroupViewModel>(), g => g.Name == Strings.CatalogSystemInfo);
                var settings = Assert.Single(information.Items.OfType<CatalogFolderViewModel>(), f => f.Folder.Kind == CatalogFolderKind.Settings);
                await settings.ReloadAsync();
                var item = settings.Items.OfType<CatalogItemViewModel>().First();

                var dialog = tree.Dialog(settings, item);
                var catalog = new CatalogWindow { DataContext = dialog };
                catalog.Show();
                await dialog.LoadAsync();
                Pump();
                Assert.NotEmpty(dialog.Properties);
                Snapshot(catalog, "20-catalog");
                catalog.Close();

                var tasks = tree.Tasks(workspace);
                var saved = new SavedTasksWindow { DataContext = tasks };
                saved.Show();
                await tasks.LoadAsync();
                tasks.Name = "Contar";
                tasks.Content = "SELECT count(*) FROM clientes";
                await tasks.SaveCommand.ExecuteAsync(null);
                Pump();
                var task = Assert.Single(tasks.Tasks);
                Snapshot(saved, "21-tasks");
                saved.Close();

                await shell.OpenTaskAsync(workspace, task);
                Assert.Contains("count(*)", workspace.Document.GetText(), StringComparison.Ordinal);

                await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
                window.Close();
                return true;
            },
            Ct);
    }

    [Fact]
    public async Task TransferOfSeveralTables_AnalysesConfirmsAndReports()
    {
        var other = Path.Combine(_directory, "copia.db");
        await using (var connection = new SqliteConnection($"Data Source={other};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version = 1";
            await command.ExecuteNonQueryAsync(Ct);
        }

        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var create = scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>();
            foreach (var (name, path) in new[] { ("loja", TargetPath), ("copia", other) })
            {
                Assert.True((await create.ExecuteAsync(new CreateConnectionRequest(name, "sqlite", "Local", "None", path, null, null, null, false, false, 15), Ct)).IsSuccess);
            }
        }

        await HeadlessSession.Current.Dispatch(
            async Task<bool> () =>
            {
                var window = Show();
                var shell = (ShellViewModel)window.DataContext!;
                await shell.ConnectPage.OnNavigatedToAsync();
                foreach (var connection in shell.ConnectionsPage.Connections.ToList())
                {
                    await connection.OpenCommand.ExecuteAsync(null);
                }

                var source = shell.ConnectionsPage.Connections.Single(c => c.Name == "loja");
                var workspaces = shell.Pages.OfType<MyDataAdministrator.Presentation.ViewModels.Transfer.TransferViewModel>().Single();
                var from = workspaces.Connections.Single(w => w.Profile.Name == source.Name);
                await shell.ShowBatchTransferAsync(from, null);
                var page = workspaces.Batch;
                Pump();
                Assert.NotEmpty(page.Tables);

                await page.AnalyzeCommand.ExecuteAsync(null);
                Pump();
                Assert.True(page.HasPendingConfirmation, page.Status);
                Assert.Contains("CREATE TABLE", page.Ddl, StringComparison.Ordinal);
                Snapshot(window, "30-transfer-batch-confirm");

                await page.ConfirmCommand.ExecuteAsync(null);
                Pump();
                Assert.True(page.HasOutcome, page.Status);
                Assert.All(page.Outcome, row => Assert.Equal("Success", row.Kind));
                Snapshot(window, "31-transfer-batch-done");

                foreach (var workspace in workspaces.Connections.ToList())
                {
                    await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
                }

                window.Close();
                return true;
            },
            Ct);
    }

    [Fact]
    public async Task SearchOfTheDatabase_FindsObjectsAndRows_LocatesAndOpensThem()
    {
        var path = Path.Combine(_directory, "busca.db");
        await using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE clientes (id INTEGER PRIMARY KEY, nome TEXT, observacao TEXT);
                CREATE TABLE pedidos (id INTEGER PRIMARY KEY, cliente_id INTEGER, obs TEXT);
                CREATE INDEX pedidos_cliente ON pedidos (cliente_id);
                INSERT INTO clientes VALUES (1, 'Maria', 'cliente antiga'), (2, 'Ana', 'pede nota');
                INSERT INTO pedidos VALUES (10, 1, 'entregar ao cliente'), (11, 2, NULL);
                """;
            await command.ExecuteNonQueryAsync(Ct);
        }

        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var create = scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>();
            Assert.True((await create.ExecuteAsync(new CreateConnectionRequest("loja", "sqlite", "Local", "None", path, null, null, null, false, false, 15), Ct)).IsSuccess);
        }

        await HeadlessSession.Current.Dispatch(
            async Task<bool> () =>
            {
                var window = Show();
                var shell = (ShellViewModel)window.DataContext!;
                await shell.ConnectPage.OnNavigatedToAsync();
                await shell.Explorer.LoadHiddenAsync();
                await shell.ConnectionsPage.Connections.Single().OpenCommand.ExecuteAsync(null);
                var page = (MyDataAdministrator.Presentation.ViewModels.Search.SearchViewModel)shell.SearchPage;
                shell.NavigateCommand.Execute(page);
                await shell.LastNavigation;
                Pump();
                var workspace = page.Connection!;

                page.Term = "cliente";
                await page.SearchObjectsCommand.ExecuteAsync(null);
                Pump();
                Assert.Equal("Success", page.ObjectsOutcome);
                Assert.Contains(page.Objects, o => o.Name == "clientes");
                Assert.Contains(page.Objects, o => o.Name == "cliente_id");
                Snapshot(window, "32-search-objects");

                page.SelectedObject = page.Objects.Single(o => o.Name == "cliente_id");
                // The list of connections is read in the background when the window opens; a rebuild of the tree
                // that arrives after the object was located clears the selection, so it is located again.
                for (var attempt = 0; attempt < 10 && shell.Explorer.SelectedItem is not MetadataNodeViewModel; attempt++)
                {
                    await page.OpenObjectCommand.ExecuteAsync(null);
                    await Task.Delay(100, Ct);
                    Pump();
                }

                var located = Assert.IsType<MetadataNodeViewModel>(shell.Explorer.SelectedItem);
                Assert.Equal("cliente_id", located.Object.Name);
                Snapshot(window, "33-search-located");

                Assert.NotNull(Find<Button>(window, "SearchInDataButton").Command);
                await page.SearchInDataCommand.ExecuteAsync(null);
                Pump();
                Assert.True(page.HasPlan, page.DataStatus);
                await page.SearchDataCommand.ExecuteAsync(null);
                Pump();
                Assert.Equal("Success", page.DataOutcome);
                Assert.Equal(2, page.Findings.Count);
                Snapshot(window, "34-search-data");

                page.SelectedFinding = page.Findings.Single(f => f.Table == "pedidos" || f.Table.EndsWith(".pedidos", StringComparison.Ordinal));
                await page.OpenFindingCommand.ExecuteAsync(null);
                Pump();
                Assert.Same(workspace, shell.CurrentPage);
                var browser = workspace.ActiveTab.SelectedResult!.Browser!;
                Assert.Single(browser.Grid.Rows);
                Snapshot(window, "35-search-opened-table");

                // The opened table can be calculated as a whole, by the server, with the filter it was opened with.
                var analysis = browser.Grid.Analysis!;
                await analysis.PrepareAsync();
                analysis.Scope = analysis.Scopes.Single(s => s.Value == "table");
                Assert.True(await analysis.RunAsync(), analysis.Status);
                Pump();
                var whole = workspace.ActiveTab.SelectedResult!;
                Assert.Equal("1", whole.Rows.Single().Cells[0]);

                await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
                window.Close();
                return true;
            },
            Ct);
    }

    [Fact]
    public async Task ResultGrid_GroupsCalculatesAndDrawsCharts()
    {
        var path = Path.Combine(_directory, "vendas.db");
        await using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE vendas (id INTEGER PRIMARY KEY, regiao TEXT, mes INTEGER, valor DECIMAL(10,2), custo INTEGER);
                INSERT INTO vendas VALUES (1,'Norte',1,120.5,80),(2,'Sul',1,300,150),(3,'Norte',2,200,90),(4,'Sul',2,50,20),(5,'Leste',2,410.25,200),(6,NULL,3,15,10);
                """;
            await command.ExecuteNonQueryAsync(Ct);
        }

        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var create = scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>();
            Assert.True((await create.ExecuteAsync(new CreateConnectionRequest("vendas", "sqlite", "Local", "None", path, null, null, null, false, false, 15), Ct)).IsSuccess);
        }

        await HeadlessSession.Current.Dispatch(
            async Task<bool> () =>
            {
                var window = Show();
                var shell = (ShellViewModel)window.DataContext!;
                await shell.ConnectPage.OnNavigatedToAsync();
                await shell.ConnectionsPage.Connections.Single().OpenCommand.ExecuteAsync(null);
                var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
                await shell.LastNavigation;
                workspace.Document.SetText("SELECT regiao, mes, valor, custo FROM vendas");
                Pump();
                await workspace.ExecuteCommand.ExecuteAsync(null);
                Pump();
                var grid = workspace.ActiveTab.SelectedResult!;

                // The window: it says what it calculates over.
                grid.GroupCommand.Execute(null);
                await WaitUntilAsync(() => window.OwnedWindows.OfType<AggregateWindow>().Any());
                var dialog = window.OwnedWindows.OfType<AggregateWindow>().Single();
                var analysis = grid.Analysis!;
                Assert.Equal(["loaded", "query"], analysis.Scopes.Select(s => s.Value));
                analysis.Group1 = analysis.GroupColumns.Single(c => c.Value == "regiao");
                analysis.ValueColumn = analysis.ValueColumns.Single(c => c.Value == "valor");
                foreach (var option in analysis.Functions)
                {
                    option.IsSelected = option.Function is AggregateFunction.Count or AggregateFunction.Sum or AggregateFunction.Average;
                }

                Pump();
                Snapshot(dialog, "40-aggregate-window");
                analysis.Scope = analysis.Scopes.Single(s => s.Value == "query");
                Assert.True(await analysis.RunAsync(), analysis.Status);
                dialog.Close();
                Pump();
                var calculated = workspace.ActiveTab.SelectedResult!;
                Assert.Equal(4, calculated.Rows.Count);
                Assert.Contains(Strings.AnalysisScopeQuery, calculated.ScopeNote!, StringComparison.Ordinal);
                Snapshot(window, "41-aggregate-result");

                // The chart of the calculated result, with the table that says the same.
                calculated.ShowChartCommand.Execute(null);
                Pump();
                var chart = calculated.Chart;
                chart.Category = chart.Categories[0];
                foreach (var column in chart.Values)
                {
                    column.IsSelected = column.Index is 2 or 3;
                }

                Pump();
                Assert.Null(chart.Error);
                Assert.Equal(2, chart.Model!.Series.Count);
                Assert.Equal(8, chart.Table.Count);
                Snapshot(window, "42-chart-bars");
                var scroller = Find<ScrollViewer>(window, "ChartResult");
                scroller.Offset = new Avalonia.Vector(0, 80);
                Pump();
                Snapshot(window, "42b-chart-scrolled");
                scroller.Offset = default;
                chart.Kind = chart.Kinds.Single(k => k.Value == "Line");
                Pump();
                Snapshot(window, "43-chart-lines");
                chart.Kind = chart.Kinds.Single(k => k.Value == "Pie");
                Pump();
                Assert.Single(chart.Model!.Series);
                scroller.Offset = new Avalonia.Vector(0, 170);
                Pump();
                Snapshot(window, "44b-chart-pie-scrolled");
                scroller.Offset = default;
                Pump();
                Snapshot(window, "44-chart-pie");
                chart.Kind = chart.Kinds.Single(k => k.Value == "Scatter");
                chart.Category = chart.Categories.Single(c => c.Label == calculated.Columns[1]);
                Pump();
                Assert.Null(chart.Error);
                Snapshot(window, "45-chart-scatter");
                var png = MyDataAdministrator.Presentation.Controls.Diagram.DataChart.RenderPng(chart.Model!);
                Assert.Equal(0x89, png[0]);
                if (Environment.GetEnvironmentVariable("MDA_SMOKE_SCREENSHOTS") is { Length: > 0 } folder)
                {
                    await File.WriteAllBytesAsync(Path.Combine(folder, "46-chart-file.png"), png, Ct);
                }

                // A column of text cannot be drawn: it says so and draws nothing.
                chart.Kind = chart.Kinds.Single(k => k.Value == "Bar");
                chart.Category = chart.Categories[1];
                chart.Values[0].IsSelected = true;
                Pump();
                Assert.Null(chart.Model);
                Assert.NotNull(chart.Error);

                await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
                window.Close();
                return true;
            },
            Ct);
    }

    [Fact]
    public async Task ClosedSession_IsReleased_WithItsEditorsAndResults()
    {
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            Assert.True((await scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>().ExecuteAsync(
                new CreateConnectionRequest("loja", "sqlite", "Local", "None", TargetPath, null, null, null, false, false, 15), Ct)).IsSuccess);
        }

        await HeadlessSession.Current.Dispatch(
            async Task<bool> () =>
            {
                var window = Show();
                var shell = (ShellViewModel)window.DataContext!;
                await shell.ConnectPage.OnNavigatedToAsync();
                var closed = await OpenRunAndCloseAsync(shell);

                // AvaloniaEdit remembers the last focused element in a static field: the user goes on in another control.
                Pump();
                Assert.True(Find<TextBox>(window, "ConnectionFilter").Focus());

                // The last answer, a frame and the layout may still hold it for a moment.
                for (var attempt = 0; attempt < 50 && closed.IsAlive; attempt++)
                {
                    Pump();
                    await Task.Delay(20, Ct);
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                Assert.False(closed.IsAlive, "The closed workspace is still referenced.");
                window.Close();
                return true;
            },
            Ct);
    }

    [Fact]
    public async Task ManualTransaction_IsShown_AsksOnClosing_AndCommits()
    {
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            Assert.True((await scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>().ExecuteAsync(
                new CreateConnectionRequest("loja", "sqlite", "Local", "None", TargetPath, null, null, null, false, false, 15), Ct)).IsSuccess);
        }

        await HeadlessSession.Current.Dispatch(
            async Task<bool> () =>
            {
                var window = Show();
                var shell = (ShellViewModel)window.DataContext!;
                await shell.ConnectPage.OnNavigatedToAsync();
                await shell.ConnectionsPage.Connections[0].OpenCommand.ExecuteAsync(null);
                var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
                await shell.LastNavigation;
                Pump();
                Assert.True(workspace.CanControlTransaction);

                await workspace.ToggleAutoCommitCommand.ExecuteAsync(null);
                workspace.Document.SetText("DELETE FROM clientes WHERE 1 = 0");
                await workspace.ExecuteCommand.ExecuteAsync(null);
                if (workspace.ActiveTab.Confirmation is not null)
                {
                    await workspace.ActiveTab.ConfirmRunCommand.ExecuteAsync(null);
                }

                Pump();
                Assert.True(workspace.HasOpenTransaction, workspace.Status);
                shell.RefreshEditorStatus();
                Assert.NotEmpty(shell.TransactionNotice);
                Snapshot(window, "40-transaction");

                await workspace.CloseCommand.ExecuteAsync(null);
                Pump();
                Assert.True(workspace.HasPendingSessionClose);
                Assert.True(Find<Button>(window, "CommitAndCloseButton").IsVisible);

                await workspace.CommitAndCloseCommand.ExecuteAsync(null);
                Assert.IsNotType<SessionWorkspaceViewModel>(shell.CurrentPage);
                window.Close();
                return true;
            },
            Ct);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> OpenRunAndCloseAsync(ShellViewModel shell)
    {
        await shell.ConnectionsPage.Connections[0].OpenCommand.ExecuteAsync(null);
        var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
        await shell.LastNavigation;
        workspace.Document.SetText("SELECT * FROM clientes");
        Pump();
        await workspace.ExecuteCommand.ExecuteAsync(null);
        Pump();
        Assert.Single(workspace.Results);
        shell.CurrentPage = shell.Pages.OfType<MonitorViewModel>().Single();
        await shell.LastNavigation;
        Pump();
        shell.CurrentPage = workspace;
        await shell.LastNavigation;
        Pump();
        await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
        Assert.IsNotType<SessionWorkspaceViewModel>(shell.CurrentPage);
        await shell.LastNavigation;
        return new WeakReference(workspace);
    }

    private static T Find<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
            ?? throw new InvalidOperationException($"Control '{name}' not found.");

    private static void Type(Window window, InputElement box, string text)
    {
        // The editor template (scroll viewer, text area) is applied and measured on later layout passes.
        for (var attempt = 0; attempt < 50 && !(box.Focus() && box.IsFocused); attempt++)
        {
            Pump();
            Thread.Sleep(10);
        }

        Assert.True(box.IsFocused, $"The {box.GetType().Name} did not get focus (bounds {box.Bounds}).");
        window.KeyTextInput(text);
        Pump();
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the UI.");
            Pump();
            await Task.Delay(20, Ct);
        }
    }

    private static void Snapshot(Window window, string name)
    {
        var folder = Environment.GetEnvironmentVariable("MDA_SMOKE_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        Pump();
        Directory.CreateDirectory(folder);
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
    }
}
