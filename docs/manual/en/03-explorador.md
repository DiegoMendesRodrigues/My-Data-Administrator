# The object explorer {#explorador}

The **Connections** panel is a tree: groups, connections and, inside each open connection, the database objects. A connected connection is marked with a green dot. Expanding a closed connection connects it.

![The open connection tree](shot:explorer-tree)

## What appears in the tree {#arvore}

Depending on the database, you see folders such as **Tables**, **Views**, **Materialized views**, **Collections**, **Indexes**, **Functions**, **Procedures**, **Sequences**, **Triggers**, **Synonyms**, **Packages**, **Data types** and **Foreign tables**. Some databases organize everything inside **Schemas**. Inside a table there are **Columns**, **Keys**, **Foreign keys**, **Indexes** and **Triggers**.

In PostgreSQL and SQL Server, the **Databases** folder lets you open other databases of the server. Each open database is a session of its own.

Very large lists show only the first objects and say so. An empty folder may mean that the user has no permission to see the objects.

## Actions on the connection {#menu-conexao}

Right-click a connection to:

- **SQL editor**: opens the editor on the session. Double-clicking a connected connection does the same.
- **New connection…**, **Edit connection...** and **Rename**.
- **Connect**, **Disconnect** and **Refresh**.
- **Test**, **Duplicate** and **Delete**.
- **Import data...**, **Search the database...** and **Compare/Migrate**.
- **Vacuum database**, when the database offers it.
- **Filter...**: chooses which connections appear in the panel. Open connections stay visible.
- **Clear Filters**: removes the filter.

## Refresh the tree {#atualizar-arvore}
<!-- covers: refreshConnection, refreshTables -->

With the focus on the panel, {key:refreshConnection} reads the selected connection again. On the **Tables** folder, {key:refreshTables} or the **Refresh** item reads the tables again.

## Groups {#grupos}

Groups organize the connections. Right-clicking a group or an empty area of the panel offers:

- **Create a group**
- **Rename** and **Delete group**
- **Manage groups**, which lists the groups with their number of connections
- **Filter...** and **Clear Filters**, to choose which groups appear

To move a connection, drag it to the desired group. The group can also be entered on the **Advanced** tab of the connection.

## The Tables folder {#pasta-tabelas}

On right-clicking the **Tables** folder:

- **SQL editor**
- **Create new table...**
- **Show all tables**
- **Filter...**: check the tables that should appear; the choice lasts while the session is open
- **Clear Filters**
- **View model** (see [Modeling](#modelagem))
- **Import data...** and **Transfer tables...**
- **Refresh**

When there is a filter, the folder shows an icon and the count, such as (3 of 5).

The other folders have similar menus, with **Create a new index**, **Create a new view** and other items according to the type.

## The menu of a table {#menu-tabela}

Right-clicking a table brings up:

- **Add to favorites** (see [Favorites](#favoritos))
- **Open data**: shows the rows in the grid. Double-clicking a table, view or collection does the same.
- **Generate SQL**, with **SELECT**, **INSERT**, **UPDATE**, **DELETE**, **MERGE** and **DDL**. The text goes to the editor; nothing is executed.
- **Edit...**, with **Columns**, **Keys**, **Foreign keys**, **References**, **Indexes** and **Triggers** (see [Table screen](#tela-tabela))
- **View model**, **Export data...**, **Import data...**, **Generate fictitious data...**, **Compare data with...** and **Transfer tables...**
- **Copy**, **Paste**, **Rename**, **Empty table**, **Delete table** and **Vacuum table**

On columns there is **View column**. On views, **Drop view**. Some objects offer **Edit definition**, **Alter sequence**, **Refresh view data** and **Drop object**. Items the database does not support do not appear.

## Favorites, bookmarks and project in the panel {#painel-projeto}

The **Project** tab of the navigation panel shows the open project, its files, favorites and bookmarks. See [Projects and Git](#projetos).
