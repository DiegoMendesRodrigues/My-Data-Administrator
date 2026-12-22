using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>One keyboard shortcut.</summary>
/// <param name="Keys">The keys as the menus write them.</param>
/// <param name="Description">What it does.</param>
public sealed record ShortcutItem(string Keys, string Description);

/// <summary>Shortcuts of one area.</summary>
/// <param name="Title">Name of the area.</param>
/// <param name="Items">Its shortcuts.</param>
public sealed record ShortcutGroup(string Title, IReadOnlyList<ShortcutItem> Items);

/// <summary>
/// Every keyboard shortcut of the application, shown by Ajuda, Teclas de atalho. A new shortcut must be added here: a test fails when a
/// menu shows one that is missing.
/// </summary>
public static class ShortcutCatalog
{
    /// <summary>The groups in the current language, in two columns: even indexes on the left, odd ones on the right.</summary>
    public static IReadOnlyList<ShortcutGroup> Groups =>
    [
        new(Strings.MenuFile,
        [
            new("Ctrl+T", Strings.MenuNewScript),
            new("Ctrl+O", Strings.MenuOpenScript),
            new("Ctrl+S", Strings.MenuSave),
            new("Ctrl+Shift+S", Strings.MenuSaveAs),
            new("Ctrl+W", Strings.MenuCloseTab),
            new("Ctrl+Tab", Strings.MenuNextTab),
            new("Ctrl+Shift+Tab", Strings.MenuPreviousTab),
            new("Alt+F4", Strings.MenuExit),
        ]),
        new(Strings.MenuSql,
        [
            new("Ctrl+Enter", Strings.ShortcutExecute),
            new("F5", Strings.ShortcutExecuteScript),
            new("Ctrl+Space", Strings.ShortcutComplete),
            new("Ctrl+F", Strings.ShortcutFind),
            new("F3", Strings.ShortcutFindNext),
            new("Shift+F3", Strings.ShortcutFindPrevious),
            new("F6", Strings.ShortcutRegions),
            new("Shift+F6", Strings.ShortcutRegionsBack),
        ]),
        new(Strings.MenuEdit,
        [
            new("Ctrl+Z", Strings.MenuUndo),
            new("Ctrl+Y", Strings.MenuRedo),
            new("Ctrl+X", Strings.MenuCut),
            new("Ctrl+C", Strings.MenuCopy),
            new("Ctrl+V", Strings.MenuPaste),
            new("Ctrl+A", Strings.MenuSelectAll),
        ]),
        new(Strings.ShortcutsGroupView,
        [
            new("Alt+Left", Strings.MenuBack),
            new("Alt+Right", Strings.MenuForward),
            new("F11", Strings.MenuFullScreen),
        ]),
        new(Strings.ShortcutsGroupDiagram,
        [
            new("+", Strings.ShortcutZoomIn),
            new("-", Strings.ShortcutZoomOut),
            new("0", Strings.ShortcutZoomReset),
            new("← ↑ → ↓", Strings.ShortcutPan),
        ]),
    ];
}
