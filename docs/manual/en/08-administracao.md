# Administration and database objects {#administracao}

Create, alter and delete tables, indexes and other objects without writing SQL. Every action shows the command before running and requires confirmation.

## Create a table {#tela-tabela}
<!-- covers: newTable -->

On right-clicking the **Tables** folder, choose **Create new table...** ({key:newTable}).

![The new table screen](shot:admin-create-table)

At the top are the **Table name**, the **Table description** (not every database stores it) and, when there is one, the type. The tabs are:

- **Columns**: **Column name**, **Data type**, **Length**, **Not null**, **Auto increment**, **Primary key**, **Default** and **Description**
- **Keys**: composite unique keys and `CHECK` constraints
- **Foreign keys**: columns, **Target table**, target columns, **On delete** and **On update**
- **Indexes**: name, columns and **Unique**
- **References**: keys of other tables that point to this one
- **Triggers**: opens a template in the editor
- **DDL**: the command, updated as you fill in the form
- **Virtual**: items that exist only in the application and are not kept when the tab is closed

Click **Save**, check the command and use **Confirm and create**. **Revert** discards what you changed. If the creation stops halfway, the application says how many steps were applied.

## Alter a table {#alterar-tabela}

In the table menu, **Edit...** opens the same screen on the chosen tab. When saving, check the commands and use **Confirm and run**. In some cases the screen refuses changes that would lose information (for example, a partial index) and asks for the SQL editor.

Databases that do not support the screen show a warning. Firebird does not allow renaming tables, and in SQLite some column changes are not possible.

## Copy and paste a table {#copiar-tabela}
<!-- covers: copyTable, pasteTable -->

Select the table and use {key:copyTable}; select the destination and use {key:pasteTable} (or **Copy** and **Paste** in the menu). The **Paste table** window asks for the **Name of the new table**, lets you **Copy the data too** and shows the command in **Review command**. Foreign keys are not copied.

## Rename, empty and delete {#renomear-excluir}
<!-- covers: renameTable, dropTable -->

- **Rename** ({key:renameTable}): does not update views and procedures that use the table.
- **Empty table**: erases the rows and keeps the table. In SQLite and Firebird it is a `DELETE`, which fires triggers.
- **Delete table** ({key:dropTable}): erases the table and the data.

All three show the window with the **Script that will run** and ask for **Execute**. In a read-only profile, the action is blocked. In MySQL and others, the database commits the statement immediately: there is no way to undo it.

## Schemas, views and other objects {#outros-objetos}
<!-- covers: createSchema, dropSchema, dropView, dropObject, refreshView, alterSequence, editDefinition -->

Depending on the database, the menu offers:

- **New schema** and **Drop schema**
- **Drop view** and **Drop object**
- **Refresh view data** (materialized view; whoever reads it waits until it finishes)
- **Alter sequence**: increment, minimum, maximum, cache, next value and cycle
- **Edit definition**: opens the text of the object in the editor

To create, use the **New sequence**, **New function** or **New procedure** items of the folders. Overloaded routines (same name) need to be altered through the editor.

## Vacuum {#vacuum}

**Vacuum table** and **Vacuum database** exist in PostgreSQL and DuckDB; in SQLite, only the database one. In DuckDB, it only updates statistics.

## Server folders {#pastas-servidor}

Below the connection, **Databases**, **System information** and **Administer** may appear. Double-click an item (or use **Properties**) to see the details and the definition. **New...** in the folder menu creates the object when the database allows it; **Preview script** shows the command and **Confirm and run** runs it. Some commands can only be copied (**Copy command**) and executed on the server.

**Administer** › **Tasks** stores a script or a backup path. A task runs only when you open it; there is no scheduling.

To create a database, use **New database...** (or the **Databases** folder), when available.

## Users and permissions {#usuarios}

The **Security** folder, with **Users** and **Roles**, appears where the database offers it (PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird and others). Use **New user...** or **New role...** in the folder menu, or double-click an item.

The screen has **General**, **Member of**, **Members** and **Privileges**. Each field has an explanation. The flow is:

1. Fill in the fields and click **Save**. The application shows the SQL in **Pending changes**, with the password hidden.
2. Check it in **Show SQL**.
3. Click **Apply**, or **Discard**.

To grant, choose the privilege and the object in **Grant a permission**; to revoke, select the row and click **Revoke the selected one**. With these commands, a failure halfway may leave the change partial. The application warns you if you are changing your own access, `PUBLIC` or the last superuser. If you change the password of the connection itself, it asks whether to update the saved password.

The `PUBLIC` group is read-only. SQLite and DuckDB have no users.
