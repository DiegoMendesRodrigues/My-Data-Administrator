# Import and export {#importar-exportar}

You take data from a table or query to a file, and bring a file into a table. It works with relational databases (ODBC only exports).

## Export {#exportar}

There are three ways: **Export data** in the grid footer, **Export data...** in the cell menu or in the table menu.

![Data export](shot:export-panel)

1. Adjust the **Export options**, if you like.
2. Click **Export data** and choose the file name and format.
3. Follow the progress; **Cancel** interrupts it.

The formats are **CSV**, **TSV**, **JSON**, **JSON Lines** (one object per line), **Excel (XLSX)** and **SQL script (INSERT)**.

The options are **Header** (column names), **UTF-8 BOM (Excel)** and **Protect formulas** (prevents texts from becoming formulas in a spreadsheet).

The export reads the whole table (with the filter and order of the grid), not just the page. Exporting the result of a query executes the command again. XLSX has a limit of 1,048,575 rows, and the application warns you when it cuts or converts a value.

## Import {#importar}

Use **Import data...** in the menu of a table, of the **Tables** folder or of the connection. The **Data transfer** wizard opens.

![The import wizard](shot:import-panel)

1. **Import source**: choose the **Source format**: CSV, TSV, XLSX, JSON or JSONL.
2. **Input file**: choose the file. Adjust **The first row is the header**, **Latin-1 encoding (instead of UTF-8)** and the delimiter.
3. **Table mapping**: choose **Existing table** or **New table** and link each table column to a file column. For a new table, check the suggested types and the primary key.
4. **Data load settings**: for XLSX, choose the **Sheet**; check, if you like, **An empty field in a text column becomes NULL**.
5. **Confirmation**: check the summary and click **Import**.

Use **Next** and **Back** to move between the steps.

Valid rows are inserted and stay in the database even if others fail. Importing the same file again may duplicate rows. At the end, the application shows how many went in and which did not, and you can save the report as TXT, CSV or XLSX.

To practice, export the `products` table as CSV and import it into a new table called `products_copy`.
