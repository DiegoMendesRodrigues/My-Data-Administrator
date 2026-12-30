using System.Globalization;
using System.Reflection;
using System.Resources;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.History;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.UI.Tests;

public sealed class ShellAndPagesTests
{
    private static readonly AppInfo Info = new("0.1.0");

    internal static ConnectionProfileDto Dto(string name, bool readOnly = false) =>
        new(Guid.NewGuid(), name, "sqlite", "Local", "None", "C:/app.db", null, null, readOnly, false, 15, false);

    internal static (ShellViewModel Shell, ConnectionsViewModel Connections, WorkspaceHost Workspaces) Build(
        FakeBackend backend, FakeFileDialog? files = null, FakeScriptFileService? scripts = null, MyDataAdministrator.Application.Contracts.Monitoring.AlertSignal? alertSignal = null)
    {
        var workspaces = new WorkspaceHost();
        var connections = new ConnectionsViewModel(new FakeRunner(backend), workspaces, files ?? new FakeFileDialog(), new FakeEditorDocumentFactory(), scripts ?? new FakeScriptFileService(), new FakeStatementSplitter(), new FakeDialectRegistry(), new FakeCompletionService(), new FakeSimpleSelectAnalyzer(), new FakeLineBreaker(), new FakeFormatter());
        return (new ShellViewModel(connections, new QueryHistoryViewModel(new FakeRunner(backend), workspaces), new MyDataAdministrator.Presentation.ViewModels.Audit.AuditViewModel(new FakeRunner(backend)), new MyDataAdministrator.Presentation.ViewModels.Model.ModelViewModel(new FakeRunner(backend), workspaces, new FakeModelSerializer(), new FakeModelFileService(), new FakeDiagrams(), new FakeImages(), new FakeDictionary()), new MyDataAdministrator.Presentation.ViewModels.Compare.CompareViewModel(new FakeRunner(backend), workspaces, new FakeModelSerializer(), new FakeModelFileService()), new MyDataAdministrator.Presentation.ViewModels.Transfer.TransferViewModel(new FakeRunner(backend), workspaces), new MonitorViewModel(new FakeRunner(backend), workspaces), new MetricsViewModel(new FakeRunner(backend), workspaces), new QueriesViewModel(new FakeRunner(backend), workspaces), new AlertsViewModel(new FakeRunner(backend), workspaces), new BackupViewModel(new FakeRunner(backend), workspaces, backend.Paths), new AiViewModel(new FakeRunner(backend)), alertSignal ?? new MyDataAdministrator.Application.Contracts.Monitoring.AlertSignal(), new PreferencesViewModel(new FakeRunner(backend), new FakeDataLocation(), files ?? new FakeFileDialog()), new ConnectViewModel(connections), new MyDataAdministrator.Presentation.ViewModels.Search.SearchViewModel(new FakeRunner(backend), workspaces), new ShortcutMap(new FakeRunner(backend)), new AboutViewModel(Info), workspaces, new DebugViewModel(new FakeRunner(backend))), connections, workspaces);
    }

    [Fact]
    public void Shell_StartsEmptyAndListsPagesInOrder()
    {
        var shell = Build(new FakeBackend()).Shell;

        Assert.Same(shell.Empty, shell.CurrentPage);
        Assert.Empty(shell.OpenTabs);
        Assert.Null(shell.SelectedTab);
        Assert.Collection(
            shell.Pages,
            p => Assert.IsType<ConnectionsViewModel>(p),
            p => Assert.IsType<QueryHistoryViewModel>(p),
            p => Assert.IsType<MyDataAdministrator.Presentation.ViewModels.Audit.AuditViewModel>(p),
            p => Assert.IsType<MyDataAdministrator.Presentation.ViewModels.Model.ModelViewModel>(p),
            p => Assert.IsType<MyDataAdministrator.Presentation.ViewModels.Compare.CompareViewModel>(p),
            p => Assert.IsType<MyDataAdministrator.Presentation.ViewModels.Transfer.TransferViewModel>(p),
            p => Assert.IsType<MonitorViewModel>(p),
            p => Assert.IsType<MetricsViewModel>(p),
            p => Assert.IsType<QueriesViewModel>(p),
            p => Assert.IsType<AlertsViewModel>(p),
            p => Assert.IsType<BackupViewModel>(p),
            p => Assert.IsType<AiViewModel>(p),
            p => Assert.IsType<MyDataAdministrator.Presentation.ViewModels.Search.SearchViewModel>(p),
            p => Assert.IsType<DebugViewModel>(p),
            p => Assert.IsType<PreferencesViewModel>(p),
            p => Assert.IsType<ConnectViewModel>(p));
        Assert.Empty(shell.NavigationItems);
    }

    [Fact]
    public void Shell_AnUnusedPageClosesWhenAnotherOpensAndAUsedOneStays()
    {
        var shell = Build(new FakeBackend()).Shell;

        shell.NavigateCommand.Execute(shell.AuditPage);
        shell.MarkPageUsed();
        shell.NavigateCommand.Execute(shell.ModelPage);
        shell.NavigateCommand.Execute(shell.ComparePage);

        Assert.Equal([shell.AuditPage, shell.ComparePage], shell.OpenTabs);
        shell.BackCommand.Execute(null);
        Assert.Same(shell.ModelPage, shell.CurrentPage);
    }

    [Fact]
    public async Task Shell_TheConnectionFormIsAWindowAndKeepsThePage()
    {
        var shell = Build(new FakeBackend()).Shell;

        shell.NewConnectionCommand.Execute(null);
        await shell.LastNavigation;
        Assert.NotNull(shell.ConnectionsPage.Editor);
        Assert.Same(shell.Empty, shell.CurrentPage);

        shell.ConnectionsPage.Editor!.CancelCommand.Execute(null);

        Assert.Null(shell.ConnectionsPage.Editor);
        Assert.Empty(shell.OpenTabs);
    }

    [Fact]
    public void Shell_APageOutsideTheNavigationPanelKeepsItsTabAndSelectsNothing()
    {
        var shell = Build(new FakeBackend()).Shell;

        shell.NavigateCommand.Execute(shell.AuditPage);
        shell.NavigationSelection = null;

        Assert.Same(shell.AuditPage, shell.CurrentPage);
        Assert.Null(shell.NavigationSelection);
        Assert.Contains(shell.AuditPage, shell.OpenTabs);
    }

    [Fact]
    public void Shell_NavigationKeepsBackAndForwardHistory()
    {
        var shell = Build(new FakeBackend()).Shell;
        var connections = shell.Pages[0];

        shell.NavigateCommand.Execute(shell.ConnectPage);
        shell.MarkPageUsed();
        shell.NavigateCommand.Execute(connections);
        Assert.True(shell.CanGoBack);
        shell.BackCommand.Execute(null);
        Assert.Same(shell.ConnectPage, shell.CurrentPage);
        Assert.True(shell.CanGoForward);
        shell.ForwardCommand.Execute(null);
        Assert.Same(connections, shell.CurrentPage);
        Assert.Contains(connections, shell.OpenTabs);
    }

    [Fact]
    public async Task Preferences_ApplyOnlyOnSaveAndCancelRestores()
    {
        var backend = new FakeBackend();
        var location = new FakeDataLocation();
        var preferences = new PreferencesViewModel(new FakeRunner(backend), location, new FakeFileDialog());
        await preferences.LoadAsync();

        preferences.SelectedTheme = preferences.Themes.Single(t => t.Value == "dark");
        preferences.DraftShowStatusBar = false;
        Assert.Equal("system", preferences.ThemeValue);
        preferences.CancelCommand.Execute(null);
        Assert.Equal("system", preferences.SelectedTheme!.Value);
        Assert.True(preferences.DraftShowStatusBar);

        preferences.SelectedTheme = preferences.Themes.Single(t => t.Value == "dark");
        preferences.SelectedLanguage = preferences.Languages.Single(l => l.Value == "en");
        await preferences.SaveCommand.ExecuteAsync(null);

        Assert.Equal("dark", preferences.ThemeValue);
        Assert.Equal("dark", backend.Appearance.Theme);
        Assert.Equal("en", backend.Appearance.Language);
        Assert.Equal(Strings.PrefRestart, preferences.Status);
        Assert.Null(location.Requested);
    }

    [Fact]
    public async Task Preferences_AnInvalidFolderSavesNothing()
    {
        var backend = new FakeBackend();
        var location = new FakeDataLocation { Result = new(DataFolderProblem.NotWritable) };
        var preferences = new PreferencesViewModel(new FakeRunner(backend), location, new FakeFileDialog { NextFolder = "/other" });
        await preferences.LoadAsync();

        preferences.SelectedTheme = preferences.Themes.Single(t => t.Value == "dark");
        await preferences.BrowseCommand.ExecuteAsync(null);
        await preferences.SaveCommand.ExecuteAsync(null);

        Assert.Equal("/other", location.Requested);
        Assert.Equal(Strings.PrefFolderNotWritable, preferences.ErrorMessage);
        Assert.Equal("system", backend.Appearance.Theme);
    }

    [Fact]
    public async Task Preferences_AWindowMenuSwitchIsSavedAtOnceAndKeptByThePage()
    {
        var backend = new FakeBackend();
        var preferences = new PreferencesViewModel(new FakeRunner(backend), new FakeDataLocation(), new FakeFileDialog());
        await preferences.LoadAsync();

        preferences.ShowStatusBar = false;
        await Wait.ForAsync(() => !backend.Appearance.ShowStatusBar);

        Assert.False(preferences.DraftShowStatusBar);
    }

    [Fact]
    public async Task NavigatingToConnections_LoadsProfiles()
    {
        var backend = new FakeBackend { Connections = [Dto("Alpha", readOnly: true), Dto("Beta")] };
        var (shell, connections, _) = Build(backend);

        shell.CurrentPage = connections;
        await shell.LastNavigation;

        Assert.Equal(["Alpha", "Beta"], connections.Connections.Select(c => c.Name));
        Assert.True(connections.Connections[0].ReadOnly);
        Assert.Equal("sqlite · C:/app.db", connections.Connections[0].Details);
        Assert.False(connections.IsEmpty);
        Assert.False(connections.IsLoading);
        Assert.False(connections.HasError);
    }

    [Fact]
    public async Task Connections_EmptyList_ShowsEmptyState()
    {
        var connections = Build(new FakeBackend()).Connections;

        await connections.RefreshCommand.ExecuteAsync(null);

        Assert.True(connections.IsEmpty);
    }

    [Fact]
    public async Task Connections_Failure_ShowsErrorAndClearsList()
    {
        var backend = new FakeBackend { Connections = [Dto("Old")] };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);

        backend.ListError = new Error("storage.read_failed", "Disk unavailable.", ErrorCategory.LocalStorage);
        await connections.RefreshCommand.ExecuteAsync(null);

        Assert.True(connections.HasError);
        Assert.Contains("Disk unavailable.", connections.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(connections.Connections);
        Assert.False(connections.IsEmpty);
    }

    [Fact]
    public void About_ShowsVersionAndWebsiteLanguage()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.EndsWith("?lang=en", new AboutViewModel(Info).WebsiteUri.ToString(), StringComparison.Ordinal);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pt-BR");
            Assert.EndsWith("?lang=pt-BR", new AboutViewModel(Info).WebsiteUri.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        var about = new AboutViewModel(Info);

        Assert.Contains("0.1.0", about.Version, StringComparison.Ordinal);
    }

    [Fact]
    public void Shortcuts_EveryMenuGestureRefersToAFunction()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "MyDataAdministrator.sln")))
        {
            root = root.Parent!;
        }

        var window = File.ReadAllText(Path.Combine(root.FullName, "src", "Presentation", "Presentation.Controls", "Views", "MainWindow.axaml"));
        var shown = System.Text.RegularExpressions.Regex.Matches(window, @"Shortcuts\.Keys\[(\w+)\]").Select(m => m.Groups[1].Value).Distinct();
        var listed = ShortcutRegistry.All.Select(c => c.Id).ToHashSet();

        Assert.NotEmpty(shown);
        Assert.All(shown, id => Assert.Contains(id, listed));

        // The context menus: a text Tag names the function whose keys the item shows, and a written gesture is a known one.
        var menus = string.Concat(Directory
            .EnumerateFiles(Path.Combine(root.FullName, "src", "Presentation", "Presentation.Controls", "Views"), "*.axaml")
            .Select(File.ReadAllText));
        var tags = System.Text.RegularExpressions.Regex.Matches(menus, "<MenuItem\\b[^>]*?\\bTag=\"(\\w+)\"").Select(m => m.Groups[1].Value).ToList();
        var gestures = System.Text.RegularExpressions.Regex.Matches(menus, "\\bInputGesture=\"([^{\"]+)\"").Select(m => m.Groups[1].Value).ToList();

        Assert.NotEmpty(tags);
        Assert.All(tags, id => Assert.Contains(id, listed));
        Assert.All(gestures, keys => Assert.Contains(ShortcutRegistry.All, c => c.Default == keys));
    }

    [Fact]
    public void Shortcuts_DefaultsAreUniqueAndTypingKeysAreRefused()
    {
        // F5 reads the tables again when the panel has the focus and runs the script in the editor.
        var defaults = ShortcutRegistry.All.Where(c => c.Default is not null && !ShortcutRegistry.OnlyInPanel(c.Id)).Select(c => c.Default).ToList();

        Assert.Equal(defaults.Count, defaults.Distinct().Count());
        Assert.Equal(ShortcutRegistry.All.Count, ShortcutRegistry.All.Select(c => c.Id).Distinct().Count());
        Assert.All(ShortcutRegistry.All.Where(c => !c.Fixed && c.Default is not null && c.Id != "importScript"), c => Assert.True(ShortcutRegistry.IsAllowed(c.Default!), c.Default));
        Assert.All(["A", "Shift+A", "Enter", "Tab", "Ctrl+Alt+Q", "Ctrl+C", "Ctrl+D", "Escape"], g => Assert.False(ShortcutRegistry.IsAllowed(g), g));
        Assert.All(["F2", "Shift+F12", "Ctrl+K", "Alt+D1", "Ctrl+Shift+Enter"], g => Assert.True(ShortcutRegistry.IsAllowed(g), g));
    }

    [Fact]
    public async Task Shortcuts_TheUserGivesTakesAndRestoresKeys()
    {
        var shell = Build(new FakeBackend()).Shell;
        var window = new ShortcutsViewModel(shell);
        var rows = window.Groups.SelectMany(g => g.Items).ToDictionary(r => r.Id);

        window.Capture(rows["pageModel"]);
        await window.AssignAsync("Ctrl+K");
        Assert.Equal("Ctrl+K", shell.Shortcuts["pageModel"]);
        Assert.Equal("pageModel", shell.Shortcuts.Find("Ctrl+K", _ => true)!.Id);

        // Keys of another function ask first, and then leave it without any.
        window.Capture(rows["pageAudit"]);
        await window.AssignAsync("Ctrl+K");
        Assert.True(window.IsConfirming);
        Assert.Null(shell.Shortcuts["pageAudit"]);
        await window.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal("Ctrl+K", rows["pageAudit"].Keys);
        Assert.Null(rows["pageModel"].Keys);

        await window.RemoveAsync(rows["save"]);
        Assert.Null(shell.Shortcuts["save"]);
        await window.RestoreDefaultsCommand.ExecuteAsync(null);
        Assert.Equal("Ctrl+S", shell.Shortcuts["save"]);
        Assert.Null(shell.Shortcuts["pageAudit"]);
    }

    [Fact]
    public void Strings_EveryKeyExistsInEveryLanguage()
    {
        var keys = typeof(Strings).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => p.Name)
            .ToArray();
        var manager = new ResourceManager("MyDataAdministrator.Presentation.Resources.Strings", typeof(Strings).Assembly);
        var neutral = manager.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!;
        Assert.NotEmpty(keys);
        Assert.All(keys, k => Assert.False(string.IsNullOrWhiteSpace(neutral.GetString(k)), $"pt-BR missing {k}"));
        foreach (var language in new[] { "pt-PT", "en", "es", "de", "fr" })
        {
            var set = manager.GetResourceSet(CultureInfo.GetCultureInfo(language), createIfNotExists: true, tryParents: false);
            Assert.NotNull(set);
            Assert.All(keys, k =>
            {
                var text = set.GetString(k);
                Assert.False(string.IsNullOrWhiteSpace(text), $"{language} missing {k}");

                // A lost or invented {0} would break string.Format at run time.
                Assert.True(Indexes(neutral.GetString(k)!).SetEquals(Indexes(text!)), $"{language} has other placeholders in {k}");
            });
        }

        static HashSet<string> Indexes(string text) =>
            [.. System.Text.RegularExpressions.Regex.Matches(text, @"\{\d+[^}]*\}").Select(m => m.Value)];
    }

    [Fact]
    public void Strings_FollowUiCulture()
    {
        // CurrentUICulture is per thread and async flow; the static Strings.Culture would leak into
        // test classes running in parallel.
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("Connections", Strings.NavConnections);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pt-BR");
            Assert.Equal("Conexões", Strings.NavConnections);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public async Task Backup_FollowsTheConnectionTheUserWasWorkingIn()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(Dto("Senhas"));
        backend.Connections.Add(Dto("Arquivo"));
        var (shell, connections, workspaces) = Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        foreach (var node in shell.Explorer.Items.OfType<MyDataAdministrator.Presentation.ViewModels.ConnectionNodeViewModel>().ToList())
        {
            await shell.Explorer.ConnectAsync(node);
        }

        var backup = (BackupViewModel)shell.BackupPage;
        foreach (var workspace in workspaces.Workspaces.ToList())
        {
            shell.CurrentPage = workspace;
            shell.CurrentPage = backup;

            Assert.Same(workspace, backup.Connection);
        }

        Assert.Equal(2, workspaces.Workspaces.Count);
    }

    [Fact]
    public async Task ConnectionFilter_HidesTheUncheckedOnes_AndRemembersThem()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(Dto("Vendas"));
        backend.Connections.Add(Dto("Estoque"));
        var (shell, connections, _) = Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;

        var choices = shell.Explorer.Choices();
        choices.Single(c => c.Name == "Estoque").IsShown = false;
        await shell.Explorer.ShowAsync(choices);

        Assert.Equal("Vendas", Assert.IsType<MyDataAdministrator.Presentation.ViewModels.ConnectionNodeViewModel>(Assert.Single(shell.Explorer.Items)).Name);
        Assert.Single(backend.HiddenConnections);
    }

    [Fact]
    public async Task Groups_CanBeCreatedRenamedAndDeleted_AndTakeAMovedConnection()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(Dto("Vendas"));
        var (shell, connections, _) = Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        var tree = shell.Explorer;

        await tree.CreateGroupAsync("Local");
        var group = Assert.Single(tree.Items.OfType<MyDataAdministrator.Presentation.ViewModels.ConnectionFolderViewModel>());
        Assert.True(group.CanDelete);
        Assert.NotNull(tree.GroupNameProblem("local"));

        var node = Assert.Single(tree.Items.OfType<MyDataAdministrator.Presentation.ViewModels.ConnectionNodeViewModel>());
        await tree.MoveAsync(node, group);
        group = Assert.Single(tree.Items.OfType<MyDataAdministrator.Presentation.ViewModels.ConnectionFolderViewModel>());
        Assert.False(group.CanDelete);
        Assert.Equal("Vendas", Assert.Single(group.Items).Name);

        await tree.RenameGroupAsync(group.Name, "Casa");
        group = Assert.Single(tree.Items.OfType<MyDataAdministrator.Presentation.ViewModels.ConnectionFolderViewModel>());
        Assert.Equal("Casa", group.Name);
        Assert.Equal("Casa", Assert.Single(backend.Connections).Group);
        Assert.Equal(["Casa"], backend.Groups);

        // The filter of the group menu chooses which groups show.
        await tree.CreateGroupAsync("Vazio");
        var choices = tree.GroupChoices();
        choices.Single(c => c.Name == "Casa").IsShown = false;
        await tree.ShowGroupsAsync(choices);
        Assert.Equal("Vazio", Assert.Single(tree.Items.OfType<MyDataAdministrator.Presentation.ViewModels.ConnectionFolderViewModel>()).Name);
        Assert.Equal(["Casa"], backend.HiddenGroups);
        Assert.True(tree.IsFiltered);
        await tree.ClearGroupFilterAsync();
        Assert.Equal(2, tree.Items.OfType<MyDataAdministrator.Presentation.ViewModels.ConnectionFolderViewModel>().Count());
        Assert.False(tree.HasHiddenGroups);

        await tree.DeleteGroupAsync("Vazio");
        Assert.Equal([("Casa", 1)], tree.GroupSummaries());
    }
}
