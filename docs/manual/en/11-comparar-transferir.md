# Compare, synchronize and transfer {#comparar-transferir}

These screens take structure and data from one database to another. They apply to relational databases, and each one shows what it is going to do before acting.

## Compare structures {#comparar-estrutura}
<!-- covers: pageCompare -->

**Tools** › **Compare**, **Structure** tab (or **Compare/Migrate** in the connection menu).

![The schema comparison](shot:compare-schema)

1. In **Wanted structure**, choose an open connection or **Open model…**.
2. In **Current structure**, choose the connection that will be updated.
3. If you like, check **Keep the tables that only the current structure has**.
4. Click **Compare**.

The result separates **Differences**, **Incompatibilities** and **Not verifiable**, marks what is **Destructive** and shows the **Proposed script (preview)**. You can use **Export…**.

To apply it, click **Apply to the current connection…**, check the summary and use **Confirm and run**. If the database changed since the comparison, you have to compare again. Where there is a transaction for structure, a failure undoes everything; in MySQL, MariaDB and others, the previous steps remain applied, and the application warns you. Read-only connections are blocked. The **Synchronization history** lists the applications. Db2 and Aurora DSQL do not apply synchronization scripts.

**Copy data** takes the rows to empty tables of the target; checking **Replace the data of the target** erases the existing data, after showing what will be erased and asking for confirmation.

## Compare data {#comparar-dados}

Use the **Data** tab of the **Compare** page, or **Compare data with...** in the table menu.

1. Choose source, target and the tables.
2. Choose the **Key** and, if you like, ignore columns or check **Ignore trailing spaces**, **Empty text equals NULL**, **Date precision** and **Decimal places**.
3. Click **Compare data**. The result shows **Equal**, **Different**, **Only in the source** and **Only in the target**, and can be saved as a report.

To align the target, in **Synchronize target** check **Insert what is only in the source**, **Update the different rows** and/or **Delete what is only in the target** (unchecked at first) and click **Synchronize**. Everything runs in one transaction. The table needs a primary key or a non-null unique one, and there are size limits (millions of rows and 100,000 changes).

## Transfer a table {#transferir}
<!-- covers: pageTransfer -->

**Tools** › **Transfer** copies the rows of a table to another one, in another database.

![Table transfer](shot:transfer)

1. Open both connections.
2. In the **One table** mode, choose **Source**, **Target**, **Source table** and **Target table**. The target table must exist.
3. Click **Analyze** and check rows and columns.
4. If the target already has rows, choose between skipping the ones that already exist, emptying the target first or copying all of them.
5. Click **Confirm and copy**.

Where there is a transaction, a failure undoes everything. Without it, the application warns you that the rows already written remain.

## Transfer several tables {#transferir-lote}

In the **Several tables** mode (or **Transfer tables...** in the menu of the table or folder), check the **Tables of the source**, choose the action for each one (**Automatic**, **Create**, **Use existing empty** or **Ignore**) and analyze. The application shows the plan of solutions (what will be adapted or not recreated) and the **Commands that will run**. Confirm once. At the end, save the report (**Save TXT report**, **Save CSV** or **Save XLSX**).

If a transfer is interrupted, the page lists the tables that may have been left behind; nothing is erased by itself. Spatial columns are not copied.
