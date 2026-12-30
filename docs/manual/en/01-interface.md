# The application window {#interface}

![The main window](shot:main-window)

From top to bottom, the window has: the menu bar, the main toolbar, the navigation panel on the left, the central area with tabs, the context bar and the status bar.

## Menus {#menus}

The menus are:

- **File**: connections and scripts, save, close tab, refresh, preferences and exit.
- **Project**: projects, favorites, bookmarks, Git and GitHub.
- **Database**: create, edit, connect, view sessions and disconnect.
- **SQL Editor**: code templates, execute, explain plan, transactions and editor tabs.
- **Tools**: alerts, audit, backup, compare, queries, history, AI, model, monitoring, search, transfer, data generation and UUID.
- **Edit**: undo, redo, cut, copy, paste and select all.
- **Navigate**: go back, go forward and **Go to** any page.
- **Window**: show or hide parts of the window and full screen.
- **Help**: manual, keyboard shortcuts, update check and about.

> In **File**, the items **Import data…** and **Export data…** are still disabled, as is **Help** › **Check for updates**. To import and export, use the tree menus and the results grid (see [Import and export](#importar-exportar)).

## Toolbar and status bars {#barras}

The main toolbar has buttons with tooltips for the most used actions: **New connection…**, **Connect…**, **New SQL editor**, **Open script…**, **Save**, **Execute**, **Cancel execution**, **Back**, **Forward**, **Refresh**, shortcuts to some pages and **Preferences**.

The context bar shows the active session and a colored label with the environment of the connection (for example, green in development and red in production). While a command is running, it shows a progress bar.

The status bar shows the state (**Ready** or **No active editor**), the line and column of the cursor, the size of the selection, whether the connection is **Writable** or **Read-only**, the type of database and the file encoding. When there are triggered alerts, it also tells you (see [Alerts](#alertas)).

## Navigation panel {#painel-navegacao}

The panel on the left has the **Connections** and **Project** tabs. Drag the splitter to change the width. The arrow button in the panel hides it (**Hide the connections panel**) and the arrow on the edge brings it back (**Show the connections panel**).

## Tabs and navigation {#navegacao}
<!-- covers: back, forward, closePage, refresh -->

Each page (a session editor, the history, the backup and so on) opens as a tab in the central area. A tab in which you have not clicked or typed closes by itself when another one is opened. Sessions never close by themselves.

- **Navigate** › **Back** ({key:back}) and **Forward** ({key:forward}) go through the page history.
- **Navigate** › **Go to** lists all the pages.
- **File** › **Close tab** closes the current tab. The × on the tab title does the same.
- **File** › **Refresh** reads the content of the current page again.

## Window {#janela}
<!-- covers: showNavigator, showToolbar, showStatusBar, fullScreen, exit -->

In the **Window** menu you check or uncheck **Navigation panel**, **Toolbars** and **Status bar**, and turn on **Full screen** ({key:fullScreen}). The choice is saved and applies the next time you open the application.

To quit the application, use **File** › **Exit** ({key:exit}).

## Edit {#editar}
<!-- covers: undo, redo, cut, copy, paste, selectAll -->

The items of the **Edit** menu act on the SQL editor or the text box in use:

- **Undo** ({key:undo}) and **Redo** ({key:redo}).
- **Cut** ({key:cut}), **Copy** ({key:copy}) and **Paste** ({key:paste}).
- **Select all** ({key:selectAll}).

These keys are fixed and cannot be changed.

## Messages and progress {#mensagens}

The outcome of an action (saved, deleted, exported, failed) appears in a window with an icon. Form validations, row counts and progress stay on the page itself. Long operations show a progress bar, often with a button to cancel.

## About the application {#sobre}
<!-- covers: about -->

**Help** › **About** shows the version, the developer, the license (**Read the license**) and links to the website and GitHub.
