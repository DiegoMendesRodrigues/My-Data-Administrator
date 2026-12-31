using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MyDataAdministrator.Application.Contracts.Appearance;
using MyDataAdministrator.Presentation.Controls.Editor;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Manual;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Projects;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Main window; its data context is the shell view model.</summary>
public partial class MainWindow : Window
{
    private static readonly TimeSpan StatusInterval = TimeSpan.FromMilliseconds(300);
    private DispatcherTimer? _statusTimer;
    private GridLength _navigatorWidth = new(250);
    private WindowState _stateBeforeFullScreen = WindowState.Normal;

    static MainWindow() => WindowCentering.Register();

    /// <summary>Creates the window.</summary>
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        // Bubbling: a completion list, the search panel or a cell being edited takes Esc first.
        AddHandler(KeyDownEvent, OnCancelKey, RoutingStrategies.Bubble);
        StartMessages();

        // A click or a key inside a page is what keeps its tab open when another page opens.
        PageContent.AddHandler(PointerPressedEvent, (_, _) => Shell?.MarkPageUsed(), RoutingStrategies.Tunnel, handledEventsToo: true);
        PageContent.AddHandler(KeyDownEvent, (_, _) => Shell?.MarkPageUsed(), RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private ShellViewModel? Shell => DataContext as ShellViewModel;

    /// <summary>The window of the connection being created or edited, while it is open.</summary>
    public ConnectionWindow? ConnectionDialog { get; private set; }

    // The form exists while the view model has one; closing the window cancels it.
    private void OnConnectionFormChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ConnectionsViewModel.Editor) || Shell?.ConnectionsPage is not { } connections)
        {
            return;
        }

        var previous = ConnectionDialog;
        ConnectionDialog = null;
        previous?.Close();
        if (connections.Editor is not { } editor)
        {
            return;
        }

        var window = new ConnectionWindow { DataContext = editor };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(ConnectionDialog, window))
            {
                ConnectionDialog = null;
                editor.CancelCommand.Execute(null);
            }
        };
        ConnectionDialog = window;
        _ = window.ShowDialog(this);
    }

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        FitToScreen();
        if (Shell is { } shell)
        {
            shell.Appearance.PropertyChanged += OnAppearanceChanged;
            shell.ConnectionsPage.PropertyChanged += OnConnectionFormChanged;
            shell.PreferencesRequested += OnPreferencesRequestedAsync;
            shell.Appearance.SnippetsRequested += OnSnippetsRequestedAsync;
            _ = LoadAppearanceAsync(shell);
            _statusTimer = new DispatcherTimer(StatusInterval, DispatcherPriority.Background, (_, _) => Shell?.RefreshEditorStatus());
            _statusTimer.Start();
            Activated += OnActivated;
        }
    }

    // The files of the project may have changed outside the application.
    private void OnActivated(object? sender, EventArgs e)
    {
        if (Shell?.Project is { IsShown: true, HasProject: true, HasPrompt: false } project)
        {
            project.RefreshCommand.Execute(null);
        }
    }

    // A text file of a project has no draft: closing would lose its changes without a word.
    /// <inheritdoc />
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (Shell is { HasUnsavedTextFiles: true } shell && e.CloseReason != WindowCloseReason.OSShutdown)
        {
            e.Cancel = true;
            var unsaved = shell.OpenTabs.OfType<TextFileViewModel>().First(f => f.IsDirty);
            shell.CloseTabCommand.Execute(unsaved);
        }

        // An open transaction is never undone without a word (ADR-MDA-089).
        if (!e.Cancel && Shell is { } open && e.CloseReason != WindowCloseReason.OSShutdown && open.WorkspaceWithTransaction is { } pending)
        {
            e.Cancel = true;
            pending.CloseCommand.Execute(null);
        }

        base.OnClosing(e);
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _statusTimer?.Stop();
        Activated -= OnActivated;
        if (Shell is { } shell)
        {
            shell.Appearance.PropertyChanged -= OnAppearanceChanged;
            shell.ConnectionsPage.PropertyChanged -= OnConnectionFormChanged;
            shell.PreferencesRequested -= OnPreferencesRequestedAsync;
            shell.Appearance.SnippetsRequested -= OnSnippetsRequestedAsync;
        }

        base.OnClosed(e);
    }

    private async Task LoadAppearanceAsync(ShellViewModel shell)
    {
        await shell.InitializeAsync();
        ApplyTheme(shell.Appearance.ThemeValue);
        ShowNavigatorColumn(shell.Appearance.ShowNavigator);
    }

    /// <summary>The preferences window, while it is open.</summary>
    public PreferencesWindow? PreferencesDialog { get; private set; }

    private async void OnSnippetsRequestedAsync(object? sender, EventArgs e)
    {
        if (Shell?.Appearance.CreateSnippets() is { } snippets)
        {
            // Over the preferences window when it was asked from there.
            await new SnippetsWindow { DataContext = snippets }.ShowDialog(PreferencesDialog ?? (Window)this);
        }
    }

    private async void OnPreferencesRequestedAsync(object? sender, EventArgs e)
    {
        if (Shell is { } shell && PreferencesDialog is null)
        {
            PreferencesDialog = new PreferencesWindow { DataContext = shell.Appearance };
            await PreferencesDialog.ShowDialog(this);
            PreferencesDialog = null;
        }
    }

    private void OnToggleNavigator(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Shell is { } shell)
        {
            shell.Appearance.ShowNavigator = !shell.Appearance.ShowNavigator;
        }
    }

    // A hidden panel gives its column back; the width the user dragged comes back with it.
    private void ShowNavigatorColumn(bool show)
    {
        var column = MainGrid.ColumnDefinitions[0];
        if (!show && column.Width.IsAbsolute && column.Width.Value > 0)
        {
            _navigatorWidth = column.Width;
        }

        // Hidden, the column keeps only the button that brings the panel back.
        column.Width = show ? _navigatorWidth : GridLength.Auto;
    }

    private void OnAppearanceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PreferencesViewModel.ShowNavigator) && sender is PreferencesViewModel appearance)
        {
            ShowNavigatorColumn(appearance.ShowNavigator);
        }

        if (e.PropertyName == nameof(PreferencesViewModel.ThemeValue) && sender is PreferencesViewModel preferences)
        {
            ApplyTheme(preferences.ThemeValue);
        }
    }

    /// <summary>The theme follows the operating system unless the user picked one.</summary>
    private static void ApplyTheme(string theme)
    {
        if (Avalonia.Application.Current is { } app)
        {
            app.RequestedThemeVariant = theme switch
            {
                AppearanceSettingsDto.ThemeLight => ThemeVariant.Light,
                AppearanceSettingsDto.ThemeDark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
        }
    }

    // Every shortcut is handled here, before the focused control, so the user's choice wins.
    // In the panel, "new editor" and "connect" mean the connection under the selection.
    private bool OnSelectedConnection(ShellViewModel shell, string id)
    {
        if (id is not ("newScript" or "connect") || shell.Explorer.SelectedItem is not SessionNodeViewModel node
            || (FocusManager?.GetFocusedElement() as Visual)?.FindAncestorOfType<ConnectionTreeView>(includeSelf: true) is null)
        {
            return false;
        }

        if (id == "newScript")
        {
            shell.Explorer.OpenEditorCommand.Execute(node);
        }
        else if (!node.IsConnected)
        {
            _ = node.ConnectAsync();
        }

        return true;
    }

    // With the folder of tables selected in the panel, F5 reads them again and Ctrl+E opens the editor of their session.
    private bool OnSelectedTables(ShellViewModel shell, string gesture)
    {
        if ((FocusManager?.GetFocusedElement() as Visual)?.FindAncestorOfType<ConnectionTreeView>(includeSelf: true) is not { } tree)
        {
            return false;
        }

        if (shell.Explorer.SelectedItem is MetadataNodeViewModel { IsTable: true } table)
        {
            foreach (var id in new[] { "copyTable", "pasteTable", "renameTable", "dropTable" })
            {
                // A foreign table can only be copied.
                if (gesture == shell.Shortcuts.Keys[id] && (table.IsLocalTable || id == "copyTable"))
                {
                    tree.RunTableActionAsync(id, table);
                    return true;
                }
            }
        }

        if (shell.Explorer.SelectedSession is { } session && gesture == shell.Shortcuts.Keys["refreshConnection"])
        {
            _ = session.RefreshObjectsAsync();
            return true;
        }

        if (shell.Explorer.SelectedItem is not MetadataFolderViewModel folder)
        {
            return false;
        }

        if (gesture == shell.Shortcuts.Keys["refreshTables"])
        {
            _ = shell.Explorer.RefreshTablesAsync(folder);
            return true;
        }

        if (gesture == shell.Shortcuts.Keys["newScript"])
        {
            shell.Explorer.OpenEditorOf(folder);
            return true;
        }

        return false;
    }

    private async void OnGenerateDataAsync(object? sender, RoutedEventArgs e)
    {
        if (Shell is { } shell)
        {
            await GenerateDataAsync(shell);
        }
    }

    private Task GenerateDataAsync(ShellViewModel shell) =>
        shell.CurrentWorkspace is { } workspace ? GenerateDataWindow.ShowAsync(this, workspace.GenerateData()) : Task.CompletedTask;

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (Shell is not { } shell || MainMenu.IsOpen || ShortcutGestures.FromKey(e) is not { } gesture)
        {
            return;
        }

        if (OnSelectedTables(shell, gesture))
        {
            e.Handled = true;
            return;
        }

        if (shell.CurrentPage is TextFileViewModel text && gesture == shell.Shortcuts.Keys["save"])
        {
            e.Handled = true;
            text.SaveCommand.Execute(null);
            return;
        }

        var editor = (FocusManager?.GetFocusedElement() as Visual)?.FindAncestorOfType<SqlEditorHost>(includeSelf: true);
        var workspace = shell.CurrentPage is SessionWorkspaceViewModel;
        var command = shell.Shortcuts.Find(gesture, scope => scope switch
        {
            ShortcutScope.Editor => editor is not null && workspace,
            ShortcutScope.Workspace => workspace,
            ShortcutScope.Debug => shell.CurrentPage is DebugViewModel,
            _ => true,
        });
        if (command is null)
        {
            return;
        }

        // Handled even when the command cannot run now: Ctrl+Enter must not break the line while a script runs.
        e.Handled = true;
        if (OnSelectedConnection(shell, command.Id))
        {
            return;
        }

        if (command.Run is { } run)
        {
            var (target, parameter) = run(shell);
            if (target?.CanExecute(parameter) == true)
            {
                target.Execute(parameter);
            }

            return;
        }

        switch (command.Id)
        {
            case "complete":
                _ = editor!.ShowCompletionAsync();
                break;
            case "addNextOccurrence":
                editor!.AddNextOccurrence();
                break;
            case "selectAllOccurrences":
                editor!.SelectAllOccurrences();
                break;
            case "editorSelectAll" or "formatSql" or "upperCase" or "lowerCase" or "removeSpaces" or "trimStart" or "trimEnd"
                or "commentLines" or "uncommentLines" or "renameScript" or "revertScript":
                _ = this.GetVisualDescendants().OfType<SessionWorkspaceView>().FirstOrDefault()?.RunAsync(command.Id);
                break;
            case "nextRegion" or "previousRegion":
                this.GetVisualDescendants().OfType<SessionWorkspaceView>().FirstOrDefault()?.MoveRegion(command.Id == "previousRegion", Explorer.GetVisualDescendants().OfType<TreeView>().FirstOrDefault());
                break;
            case "showNavigator":
                shell.Appearance.ShowNavigator = !shell.Appearance.ShowNavigator;
                break;
            case "showToolbar":
                shell.Appearance.ShowToolbar = !shell.Appearance.ShowToolbar;
                break;
            case "showStatusBar":
                shell.Appearance.ShowStatusBar = !shell.Appearance.ShowStatusBar;
                break;
            case "fullScreen":
                ToggleFullScreen();
                break;
            case "shortcuts":
                OnShortcutsAsync(this, new RoutedEventArgs());
                break;
            case "generateUuid":
                GenerateUuid();
                break;
            case "generateData":
                if (shell.CanGenerateData)
                {
                    _ = GenerateDataAsync(shell);
                }

                break;
            case "userManual":
                OnUserManual(this, new RoutedEventArgs());
                break;
            case "checkUpdates":
                Shell?.Updates?.CheckCommand.Execute(null);
                break;
            case "about":
                OnAboutAsync(this, new RoutedEventArgs());
                break;
        }
    }

    private void OnCancelKey(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None
            && Shell is { CurrentPage: SessionWorkspaceViewModel workspace } && workspace.ExecuteCancelCommand.CanExecute(null))
        {
            workspace.ExecuteCancelCommand.Execute(null);
            e.Handled = true;
        }
    }

    private async void OnAboutAsync(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Shell is { } shell)
        {
            await new AboutWindow { DataContext = shell.About }.ShowDialog(this);
        }
    }

    private UserManualWindow? _manual;

    // The address is a constant of the application, never one read from an answer.
    private async void OnOpenDownloadPageAsync(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(UpdatesViewModel.DownloadPage);

    // Not a dialog: the manual stays open beside the application while the user follows it. One window only.
    private void OnUserManual(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Shell is not { } shell)
        {
            return;
        }

        if (_manual is not null)
        {
            _manual.Activate();
            return;
        }

        var culture = Strings.Culture ?? CultureInfo.CurrentUICulture;
        var language = ManualContent.LanguageFor(culture);
        var document = ManualParser.Parse(ManualContent.Read(language), id => shell.Shortcuts[id] ?? Strings.ManualNoShortcut);
        _manual = new UserManualWindow
        {
            DataContext = new UserManualViewModel(document, CultureInfo.GetCultureInfo(language)),
            ImageFolder = Path.Combine(AppContext.BaseDirectory, "manual", "img", language),
        };
        _manual.Closed += (_, _) => _manual = null;
        _manual.Show(this);
    }

    private async void OnShortcutsAsync(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Shell is { } shell)
        {
            await new ShortcutsWindow { DataContext = new ShortcutsViewModel(shell) }.ShowDialog(this);
        }
    }

    private void OnExit(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();

    private void OnFullScreen(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => ToggleFullScreen();

    private void ToggleFullScreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _stateBeforeFullScreen;
        }
        else
        {
            _stateBeforeFullScreen = WindowState;
            WindowState = WindowState.FullScreen;
        }
    }

    private void OnUndo(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.Undo(), box => box.Undo());

    private void OnRedo(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.Redo(), box => box.Redo());

    private void OnCut(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.Cut(), box => box.Cut());

    private void OnCopy(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.Copy(), box => box.Copy());

    private void OnPaste(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.Paste(), box => box.Paste());

    private void OnSelectAll(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.SelectAll(), box => box.SelectAll());

    /// <summary>Applies an edit command to the control that has the focus: the SQL editor or a text box.</summary>
    private void Edit(Action<AvaloniaEdit.TextEditor> onEditor, Action<TextBox> onBox)
    {
        var focused = FocusManager?.GetFocusedElement();
        switch (focused)
        {
            case TextBox box:
                onBox(box);
                break;
            case Avalonia.Visual visual when FindEditor(visual) is { } editor:
                onEditor(editor);
                break;
        }
    }

    private static AvaloniaEdit.TextEditor? FindEditor(Avalonia.Visual visual)
    {
        for (var current = visual; current is not null; current = Avalonia.VisualTree.VisualExtensions.GetVisualParent(current))
        {
            if (current is AvaloniaEdit.TextEditor editor)
            {
                return editor;
            }
        }

        return null;
    }

    /// <summary>
    /// At a high display scale (such as 150%) the fixed size can be taller than the usable screen, which
    /// pushes the top and bottom out of view; this shrinks the window to the area and centers it again.
    /// </summary>
    private void FitToScreen()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            return;
        }

        var area = screen.WorkingArea;
        var (width, height) = WindowFit.Fit(Width, Height, area.Width, area.Height, screen.Scaling);
        MinWidth = Math.Min(MinWidth, width);
        MinHeight = Math.Min(MinHeight, height);
        if (width >= Width && height >= Height)
        {
            return;
        }

        Width = width;
        Height = height;
        // A maximized window already fills the area; the size above is the one it restores to.
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        var scaling = screen.Scaling > 0 ? screen.Scaling : 1;
        Position = new PixelPoint(
            area.X + Math.Max(0, (area.Width - (int)(width * scaling)) / 2),
            area.Y + Math.Max(0, (area.Height - (int)(height * scaling)) / 2));
    }
}
