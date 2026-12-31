using System.Windows.Input;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>Where a shortcut works.</summary>
public enum ShortcutScope
{
    /// <summary>Anywhere in the main window.</summary>
    Global,

    /// <summary>While a session is the current page.</summary>
    Workspace,

    /// <summary>While the SQL editor has the focus.</summary>
    Editor,

    /// <summary>While the debugger is the current page.</summary>
    Debug,
}

/// <summary>Group of the shortcuts window.</summary>
public enum ShortcutArea
{
    /// <summary>File menu.</summary>
    File,

    /// <summary>Project menu.</summary>
    Project,

    /// <summary>Database menu.</summary>
    Database,

    /// <summary>SQL editor menu.</summary>
    Sql,

    /// <summary>Tools menu.</summary>
    Tools,

    /// <summary>Edit menu.</summary>
    Edit,

    /// <summary>Navigate, Window and Help menus.</summary>
    View,

    /// <summary>ER diagram.</summary>
    Diagram,
}

/// <summary>One function of the application that a key can start.</summary>
/// <param name="Id">Stable identifier, stored with the user's choice.</param>
/// <param name="Area">Group of the window.</param>
/// <param name="Name">Name in the current language.</param>
/// <param name="Default">Keys out of the box, or <c>null</c>.</param>
/// <param name="Fixed">Keys that belong to a control or to the system and cannot be changed.</param>
/// <param name="Scope">Where the keys work.</param>
/// <param name="Run">The command of the shell; <c>null</c> when the window itself does it.</param>
public sealed record ShortcutCommand(
    string Id,
    ShortcutArea Area,
    Func<ShellViewModel, string> Name,
    string? Default,
    bool Fixed = false,
    ShortcutScope Scope = ShortcutScope.Global,
    Func<ShellViewModel, (ICommand? Command, object? Parameter)>? Run = null);

/// <summary>
/// Every function that has or can have a keyboard shortcut. A new function or shortcut must be added here: a test fails when a menu
/// refers to one that is missing.
/// </summary>
public static class ShortcutRegistry
{
    /// <summary>All functions, in the order the window shows them.</summary>
    public static IReadOnlyList<ShortcutCommand> All { get; } =
    [
        new("newConnection", ShortcutArea.File, _ => Strings.MenuNewConnection, "Ctrl+Shift+N", Run: s => (s.NewConnectionCommand, null)),
        new("newScript", ShortcutArea.File, _ => Strings.MenuNewScript, "Ctrl+E", Run: s => (s.NewEditorCommand, null)),
        new("openScript", ShortcutArea.File, _ => Strings.MenuOpenScript, "Ctrl+O", Run: s => (s.CurrentWorkspace?.OpenFileCommand, null), Scope: ShortcutScope.Workspace),
        new("save", ShortcutArea.File, _ => Strings.MenuSave, "Ctrl+S", Run: s => (s.CurrentWorkspace?.SaveCommand, null), Scope: ShortcutScope.Workspace),
        new("saveAs", ShortcutArea.File, _ => Strings.MenuSaveAs, "Ctrl+Shift+S", Run: s => (s.CurrentWorkspace?.SaveAsCommand, null), Scope: ShortcutScope.Workspace),
        new("closeEditorTab", ShortcutArea.File, _ => Strings.ShortcutCloseEditorTab, "Ctrl+W", Run: s => (s.CurrentWorkspace?.CloseTabCommand, s.CurrentWorkspace?.ActiveTab), Scope: ShortcutScope.Workspace),
        new("closePage", ShortcutArea.File, _ => Strings.MenuCloseTab, null, Run: s => (s.CloseTabCommand, s.CurrentPage)),
        new("refresh", ShortcutArea.File, _ => Strings.MenuRefresh, null, Run: s => (s.RefreshCommand, null)),
        new("preferences", ShortcutArea.File, _ => Strings.MenuPreferences, null, Run: s => (s.NavigateCommand, s.Appearance)),
        new("exit", ShortcutArea.File, _ => Strings.MenuExit, "Alt+F4", Fixed: true),
        new("newProject", ShortcutArea.Project, _ => Strings.ProjectNew, null, Run: s => (s.NewProjectCommand, null)),
        new("openProject", ShortcutArea.Project, _ => Strings.ProjectOpenFolder, null, Run: s => (s.OpenProjectCommand, null)),
        new("closeProject", ShortcutArea.Project, _ => Strings.ProjectClose, null, Run: s => (s.Project?.CloseProjectCommand, null)),
        new("showProject", ShortcutArea.Project, _ => Strings.ProjectShow, "Ctrl+Shift+J", Run: s => (s.ShowProjectCommand, null)),
        new("cloneRepository", ShortcutArea.Project, _ => Strings.MenuGitClone, null, Run: s => (s.CloneRepositoryCommand, null)),
        new("pageGit", ShortcutArea.Project, _ => "Git", "Ctrl+Shift+G", Run: s => (s.NavigateCommand, s.GitPage)),
        new("pageGitHub", ShortcutArea.Project, _ => "GitHub", null, Run: s => (s.NavigateCommand, s.GitHubPage)),
        new("gitCommit", ShortcutArea.Project, _ => "Git: Commit", null, Run: s => (s.RunGitCommand, "commit")),
        new("gitFetch", ShortcutArea.Project, _ => "Git: " + Strings.GitFetch, null, Run: s => (s.RunGitCommand, "fetch")),
        new("gitPull", ShortcutArea.Project, _ => "Git: " + Strings.GitPull, null, Run: s => (s.RunGitCommand, "pull")),
        new("gitPush", ShortcutArea.Project, _ => "Git: " + Strings.GitPush, null, Run: s => (s.RunGitCommand, "push")),
        new("addFavorite", ShortcutArea.Project, _ => Strings.AddFavorite, "Ctrl+Shift+B", Run: s => (s.AddFavoriteCommand, null)),
        new("toggleBookmark", ShortcutArea.Project, _ => Strings.ToggleBookmark, "Ctrl+Shift+K", Run: s => (s.ToggleBookmarkCommand, null)),
        new("nextBookmark", ShortcutArea.Project, _ => Strings.NextBookmark, "Alt+PageDown", Run: s => (s.NextBookmarkCommand, null)),
        new("previousBookmark", ShortcutArea.Project, _ => Strings.PreviousBookmark, "Alt+PageUp", Run: s => (s.PreviousBookmarkCommand, null)),
        new("editConnection", ShortcutArea.Database, _ => Strings.MenuEditConnection, "F4", Run: s => (s.EditConnectionCommand, null)),
        new("newTable", ShortcutArea.Database, _ => Strings.ExplorerNewTable, "Alt+Insert", Run: s => (s.NewTableCommand, null)),
        new("refreshTables", ShortcutArea.Database, _ => Strings.ExplorerRefreshTables, "F5", Fixed: true),
        new("refreshConnection", ShortcutArea.Database, _ => Strings.ConnectionRefresh, "F5", Fixed: true),
        new("copyTable", ShortcutArea.Database, _ => Strings.TableCopy, "Ctrl+C", Fixed: true),
        new("pasteTable", ShortcutArea.Database, _ => Strings.TablePaste, "Ctrl+V", Fixed: true),
        new("renameTable", ShortcutArea.Database, _ => Strings.AdminRenameTable, "F2", Fixed: true),
        new("dropTable", ShortcutArea.Database, _ => Strings.AdminDropTable, "Delete", Fixed: true),
        new("dropView", ShortcutArea.Database, _ => Strings.AdminDropView, null, Fixed: true),
        new("createSchema", ShortcutArea.Database, _ => Strings.AdminCreateSchema, null, Fixed: true),
        new("dropSchema", ShortcutArea.Database, _ => Strings.AdminDropSchema, null, Fixed: true),
        new("dropObject", ShortcutArea.Database, _ => Strings.AdminDropObject, null, Fixed: true),
        new("refreshView", ShortcutArea.Database, _ => Strings.AdminRefreshView, null, Fixed: true),
        new("alterSequence", ShortcutArea.Database, _ => Strings.AdminAlterSequence, null, Fixed: true),
        new("editDefinition", ShortcutArea.Database, _ => Strings.AdminEditDefinition, null, Fixed: true),
        new("connect", ShortcutArea.Database, _ => Strings.MenuConnect, "Ctrl+Shift+C", Run: s => (s.NavigateCommand, s.ConnectPage)),
        new("sessions", ShortcutArea.Database, s => s.MonitorPage.Title, "Ctrl+Shift+E", Run: s => (s.NavigateCommand, s.MonitorPage)),
        new("newSqlite", ShortcutArea.Database, _ => Strings.MenuNewSqlite, null, Run: s => (s.NewDatabaseCommand, "sqlite")),
        new("newDuckDb", ShortcutArea.Database, _ => Strings.MenuNewDuckDb, null, Run: s => (s.NewDatabaseCommand, "duckdb")),
        new("disconnect", ShortcutArea.Database, _ => Strings.MenuDisconnect, null, Run: s => (s.DisconnectCommand, null)),
        new("execute", ShortcutArea.Sql, _ => Strings.ShortcutExecute, "Ctrl+Enter", Scope: ShortcutScope.Editor, Run: s => (s.CurrentWorkspace?.ExecuteCommand, true)),
        new("executeScript", ShortcutArea.Sql, _ => Strings.ShortcutExecuteScript, "F5", Scope: ShortcutScope.Editor, Run: s => (s.CurrentWorkspace?.ExecuteCommand, false)),
        new("explainPlan", ShortcutArea.Sql, _ => Strings.ShortcutExplainPlan, "Ctrl+Shift+P", Scope: ShortcutScope.Editor, Run: s => (s.CurrentWorkspace?.ExplainCommand, null)),
        new("debugContinue", ShortcutArea.Sql, _ => Strings.DebugContinue, "F9", Scope: ShortcutScope.Debug, Run: s => (s.DebugPage.ContinueCommand, null)),
        new("debugStep", ShortcutArea.Sql, _ => Strings.DebugStep, "F10", Scope: ShortcutScope.Debug, Run: s => (s.DebugPage.StepCommand, null)),
        new("debugStop", ShortcutArea.Sql, _ => Strings.DebugStop, "Shift+F9", Scope: ShortcutScope.Debug, Run: s => (s.DebugPage.StopCommand, null)),
        new("toggleAutoCommit", ShortcutArea.Sql, _ => Strings.MenuToggleAutoCommit, null, Scope: ShortcutScope.Workspace, Run: s => (s.CurrentWorkspace?.ToggleAutoCommitCommand, null)),
        new("commitTransaction", ShortcutArea.Sql, _ => Strings.MenuCommitTransaction, null, Scope: ShortcutScope.Workspace, Run: s => (s.CurrentWorkspace?.CommitCommand, null)),
        new("rollbackTransaction", ShortcutArea.Sql, _ => Strings.MenuRollbackTransaction, null, Scope: ShortcutScope.Workspace, Run: s => (s.CurrentWorkspace?.RollbackCommand, null)),
        new("cancelExecution", ShortcutArea.Sql, _ => Strings.MenuCancelExecution, "Escape", Fixed: true, Scope: ShortcutScope.Workspace),
        new("executeNewResult", ShortcutArea.Sql, _ => Strings.EditorRunNewResult, "F6", Scope: ShortcutScope.Editor, Run: s => (s.CurrentWorkspace?.ExecuteInNewResultCommand, null)),
        new("renameScript", ShortcutArea.Sql, _ => Strings.EditorRenameScript, "Ctrl+F2", Scope: ShortcutScope.Workspace),
        new("revertScript", ShortcutArea.Sql, _ => Strings.EditorRevert, null, Scope: ShortcutScope.Workspace),
        new("importScript", ShortcutArea.Sql, _ => Strings.EditorImportScript, "Ctrl+Alt+Shift+O", Scope: ShortcutScope.Workspace, Run: s => (s.CurrentWorkspace?.OpenFileCommand, null)),
        new("exportScript", ShortcutArea.Sql, _ => Strings.EditorExportScript, null, Scope: ShortcutScope.Workspace, Run: s => (s.CurrentWorkspace?.ExportScriptCommand, null)),
        new("codeSnippets", ShortcutArea.Sql, _ => Strings.SnippetTitle, null, Run: s => (s.Appearance.OpenSnippetsCommand, null)),
        new("formatSql", ShortcutArea.Sql, _ => Strings.EditorFormatSql, "Ctrl+Shift+F", Scope: ShortcutScope.Editor),
        new("upperCase", ShortcutArea.Sql, _ => Strings.EditorUpper, "Ctrl+Shift+X", Scope: ShortcutScope.Editor),
        new("lowerCase", ShortcutArea.Sql, _ => Strings.EditorLower, "Ctrl+Shift+Y", Scope: ShortcutScope.Editor),
        new("removeSpaces", ShortcutArea.Sql, _ => Strings.EditorRemoveSpaces, null, Scope: ShortcutScope.Editor),
        new("trimStart", ShortcutArea.Sql, _ => Strings.EditorTrimStart, null, Scope: ShortcutScope.Editor),
        new("trimEnd", ShortcutArea.Sql, _ => Strings.EditorTrimEnd, null, Scope: ShortcutScope.Editor),
        new("commentLines", ShortcutArea.Sql, _ => Strings.EditorComment, null, Scope: ShortcutScope.Editor),
        new("uncommentLines", ShortcutArea.Sql, _ => Strings.EditorUncomment, null, Scope: ShortcutScope.Editor),
        new("editorSelectAll", ShortcutArea.Sql, _ => Strings.EditorSelectAll, "Ctrl+T", Scope: ShortcutScope.Editor),
        new("addNextOccurrence", ShortcutArea.Sql, _ => Strings.EditorAddNextOccurrence, "Ctrl+Shift+D", Scope: ShortcutScope.Editor),
        new("selectAllOccurrences", ShortcutArea.Sql, _ => Strings.EditorSelectOccurrences, "Ctrl+Shift+L", Scope: ShortcutScope.Editor),
        new("addCursorClick", ShortcutArea.Sql, _ => Strings.EditorAddCursorClick, "Ctrl+Alt+Click", Fixed: true),
        new("columnSelection", ShortcutArea.Sql, _ => Strings.EditorColumnSelection, "Alt+Shift+← ↑ → ↓", Fixed: true),
        new("refreshResult", ShortcutArea.Sql, _ => Strings.GridRefresh, "F5", Fixed: true),
        new("complete", ShortcutArea.Sql, _ => Strings.ShortcutComplete, "Ctrl+Space", Scope: ShortcutScope.Editor),
        new("nextTab", ShortcutArea.Sql, _ => Strings.MenuNextTab, "Ctrl+Tab", Run: s => (s.CurrentWorkspace?.NextTabCommand, null), Scope: ShortcutScope.Workspace),
        new("previousTab", ShortcutArea.Sql, _ => Strings.MenuPreviousTab, "Ctrl+Shift+Tab", Run: s => (s.CurrentWorkspace?.PreviousTabCommand, null), Scope: ShortcutScope.Workspace),
        new("nextRegion", ShortcutArea.Sql, _ => Strings.ShortcutRegions, "Ctrl+F6", Scope: ShortcutScope.Workspace),
        new("previousRegion", ShortcutArea.Sql, _ => Strings.ShortcutRegionsBack, "Ctrl+Shift+F6", Scope: ShortcutScope.Workspace),
        new("editCell", ShortcutArea.Sql, _ => Strings.ShortcutEditCell, "F2", Scope: ShortcutScope.Workspace, Run: s => (s.CurrentWorkspace?.ActiveTab?.SelectedResult?.EditCellCommand, null)),
        new("gridGroup", ShortcutArea.Sql, _ => Strings.AnalysisShortcut, null, Scope: ShortcutScope.Workspace, Run: s => (s.CurrentWorkspace?.ActiveTab?.SelectedResult?.GroupCommand, null)),
        new("gridChart", ShortcutArea.Sql, _ => Strings.ChartShortcut, null, Scope: ShortcutScope.Workspace, Run: s => (s.CurrentWorkspace?.ActiveTab?.SelectedResult?.ShowChartCommand, null)),
        new("saveValue", ShortcutArea.Sql, _ => Strings.ShortcutSaveValue, null, Scope: ShortcutScope.Workspace, Run: s => (s.CurrentWorkspace?.ActiveTab?.SelectedResult?.ExportValueCommand, null)),
        new("gridMap", ShortcutArea.Sql, _ => Strings.ShortcutMap, null, Scope: ShortcutScope.Workspace, Run: s => (s.CurrentWorkspace?.ActiveTab?.SelectedResult?.ShowMapCommand, null)),
        new("find", ShortcutArea.Sql, _ => Strings.ShortcutFind, "Ctrl+F", Fixed: true),
        new("findNext", ShortcutArea.Sql, _ => Strings.ShortcutFindNext, "F3", Fixed: true),
        new("findPrevious", ShortcutArea.Sql, _ => Strings.ShortcutFindPrevious, "Shift+F3", Fixed: true),
        new("pageAlerts", ShortcutArea.Tools, s => s.AlertsPage.Title, null, Run: s => (s.NavigateCommand, s.AlertsPage)),
        new("pageAudit", ShortcutArea.Tools, s => s.AuditPage.Title, null, Run: s => (s.NavigateCommand, s.AuditPage)),
        new("pageBackup", ShortcutArea.Tools, s => s.BackupPage.Title, null, Run: s => (s.NavigateCommand, s.BackupPage)),
        new("pageCompare", ShortcutArea.Tools, s => s.ComparePage.Title, null, Run: s => (s.NavigateCommand, s.ComparePage)),
        new("pageQueries", ShortcutArea.Tools, s => s.QueriesPage.Title, null, Run: s => (s.NavigateCommand, s.QueriesPage)),
        new("pageHistory", ShortcutArea.Tools, s => s.HistoryPage.Title, null, Run: s => (s.NavigateCommand, s.HistoryPage)),
        new("pageAi", ShortcutArea.Tools, s => s.AiPage.Title, null, Run: s => (s.NavigateCommand, s.AiPage)),
        new("pageModel", ShortcutArea.Tools, s => s.ModelPage.Title, null, Run: s => (s.NavigateCommand, s.ModelPage)),
        new("pageMetrics", ShortcutArea.Tools, s => s.MetricsPage.Title, null, Run: s => (s.NavigateCommand, s.MetricsPage)),
        new("searchDatabase", ShortcutArea.Tools, _ => Strings.MenuSearchDatabase, null, Run: s => (s.NavigateCommand, s.SearchPage)),
        new("pageTransfer", ShortcutArea.Tools, s => s.TransferPage.Title, null, Run: s => (s.NavigateCommand, s.TransferPage)),
        new("generateData", ShortcutArea.Tools, _ => Strings.GenerateMenu, null),
        new("generateUuid", ShortcutArea.Tools, _ => Strings.MenuGenerateUuid, "Ctrl+Shift+U"),
        new("undo", ShortcutArea.Edit, _ => Strings.MenuUndo, "Ctrl+Z", Fixed: true),
        new("redo", ShortcutArea.Edit, _ => Strings.MenuRedo, "Ctrl+Y", Fixed: true),
        new("cut", ShortcutArea.Edit, _ => Strings.MenuCut, "Ctrl+X", Fixed: true),
        new("copy", ShortcutArea.Edit, _ => Strings.MenuCopy, "Ctrl+C", Fixed: true),
        new("paste", ShortcutArea.Edit, _ => Strings.MenuPaste, "Ctrl+V", Fixed: true),
        new("selectAll", ShortcutArea.Edit, _ => Strings.MenuSelectAll, "Ctrl+A", Fixed: true),
        new("back", ShortcutArea.View, _ => Strings.MenuBack, "Alt+Left", Run: s => (s.BackCommand, null)),
        new("forward", ShortcutArea.View, _ => Strings.MenuForward, "Alt+Right", Run: s => (s.ForwardCommand, null)),
        new("showNavigator", ShortcutArea.View, _ => Strings.MenuShowNavigator, null),
        new("showToolbar", ShortcutArea.View, _ => Strings.MenuShowToolbar, null),
        new("showStatusBar", ShortcutArea.View, _ => Strings.MenuShowStatusBar, null),
        new("fullScreen", ShortcutArea.View, _ => Strings.MenuFullScreen, "F11"),
        new("shortcuts", ShortcutArea.View, _ => Strings.MenuShortcuts, null),
        new("userManual", ShortcutArea.View, _ => Strings.MenuUserManual, "F1"),
        new("checkUpdates", ShortcutArea.View, _ => Strings.MenuCheckUpdates, null),
        new("about", ShortcutArea.View, _ => Strings.NavAbout, null),
        new("zoomIn", ShortcutArea.Diagram, _ => Strings.ShortcutZoomIn, "+", Fixed: true),
        new("zoomOut", ShortcutArea.Diagram, _ => Strings.ShortcutZoomOut, "-", Fixed: true),
        new("zoomReset", ShortcutArea.Diagram, _ => Strings.ShortcutZoomReset, "0", Fixed: true),
        new("pan", ShortcutArea.Diagram, _ => Strings.ShortcutPan, "← ↑ → ↓", Fixed: true),
    ];

    // Keys that the text editor and the text boxes already use.
    private static readonly HashSet<string> Reserved =
    [
        "Ctrl+D", "Ctrl+Delete", "Ctrl+Insert", "Ctrl+Left", "Ctrl+Right", "Ctrl+Up", "Ctrl+Down", "Ctrl+Home", "Ctrl+End",
        "Ctrl+Shift+Left", "Ctrl+Shift+Right", "Ctrl+Shift+Home", "Ctrl+Shift+End", "Ctrl+Shift+Z",
    ];

    /// <summary>Whether the keys of a command work only in the panel of connections or the result grid, so other places may use them too.</summary>
    public static bool OnlyInPanel(string id) =>
        id is "refreshConnection" or "refreshTables" or "copyTable" or "pasteTable" or "renameTable" or "dropTable" or "refreshResult";

    /// <summary>
    /// Whether the user may choose the gesture (<c>Ctrl+Alt+Shift+Key</c>): function keys alone or with Shift, other keys only with
    /// Ctrl or Alt, never one that would break typing, the editor or the system.
    /// </summary>
    public static bool IsAllowed(string gesture)
    {
        ArgumentNullException.ThrowIfNull(gesture);
        var parts = gesture.Split('+');
        var key = parts[^1];
        var modifiers = parts.AsSpan(..^1);
        var ctrl = modifiers.Contains("Ctrl");
        var alt = modifiers.Contains("Alt");
        if (Reserved.Contains(gesture) || // F5 in the panel only works with the folder of tables selected, so the editor keeps it.
        All.Any(c => c.Fixed && !OnlyInPanel(c.Id) && c.Default == gesture))
        {
            return false;
        }

        if (key.Length is 2 or 3 && key[0] == 'F' && int.TryParse(key.AsSpan(1), out var number) && number is >= 1 and <= 24)
        {
            return true;
        }

        var printable = (key.Length == 1 && char.IsAsciiLetterUpper(key[0])) || (key.Length == 2 && key[0] == 'D' && char.IsAsciiDigit(key[1]));
        var named = key is "Enter" or "Space" or "Tab" or "Delete" or "Insert" or "Home" or "End" or "PageUp" or "PageDown" or "Left" or "Right" or "Up" or "Down";

        // Ctrl+Alt with a printable key is AltGr on Windows.
        return (printable || named) && (ctrl || alt) && !(ctrl && alt && printable);
    }
}
