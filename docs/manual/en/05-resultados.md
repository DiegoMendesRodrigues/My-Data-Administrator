# Results and grid {#resultados}

The results appear below the editor and also when you use **Open data** on a table. The result line shows the command that produced it.

## Three views {#visoes}

The tabs on the left switch between:

- **Grid**: rows and columns
- **Text**: the result as text
- **Record**: one row at a time, field by field (read-only)

The grid shows the row number and an icon of the type of each column.

## Navigate and copy {#navegar-grade}
<!-- covers: refreshResult -->

In the footer there are **Refresh** ({key:refreshResult}), **First row**, **Previous row**, **Next row**, **Last row**, **Export data** and the **Result set size** (200 by default). On an open table, **Next row** at the end of the page reads the following page.

To copy, select the cell or several rows and use Ctrl+C.

The right-click menu of a cell offers **Copy**, **Paste**, **Filter**, **Clear Filters**, **Sort** (**Ascending** or **Descending**), **Edit**, **Save value as...**, **Export data...**, **Group and calculate...**, **Map**, **Chart...** and **Refresh**.

## Open the data of a table {#abrir-dados}

![The data of a table](shot:table-data)

**Open data** (or double-clicking the table) shows a page of rows. Sort by clicking the header: the sorting is done in the database, on the whole table. Without a primary key or a sort order, the order may change between pages.

If the read fails, the area shows the reason and the **Try again** button.

## Filter and sort {#filtros}

Use **Customize filters** to open the **Result sort and filter** window.

![The filters window](shot:table-filter)

For each column you set **Visible**, **Pinned** (does not scroll sideways), **Order** (**Ascending** or **Descending**), **Criterion** and **Value**. There is a **Find a column by name** field. The criteria are: **equals**, **is not**, **contains**, **starts with**, **less than**, **at most**, **greater than**, **at least**, **is null** and **is not null**. Click **Apply**.

On an open table, the filter applies in the database, to the whole table. On an editor result, it applies only to the rows already loaded and does not execute the command again. The window says which case it is.

**Remove all filters** goes back to the original.

## Value panel {#painel-valor}
<!-- covers: saveValue -->

On the right is the **Value** panel, with the content of the selected cell. It recognizes and shows **Text**, **JSON**, **XML**, **Hexadecimal**, **Image** (with **Zoom in**, **Zoom out** and **Fit**) and **Document**. Documents such as PDF and Office are not displayed: save them and open them in another program.

The **Save value as...** button writes the content to a file. Very large images (over 20 MB or 50 megapixels) can only be saved. For values read in part, use **Load the whole value** (up to 16 MiB). On editable binary columns there is **Replace with the content of a file…**.

## Group and calculate {#agrupar}
<!-- covers: gridGroup -->

**Group and calculate...** (in the footer or in the cell menu) adds up and summarizes data without writing SQL.

1. In **Calculate over**, choose the loaded rows, the selected ones, the **Whole table** or the **Whole query (runs again)**.
2. In **Group by**, check the columns.
3. Choose the **Calculations**: **Count**, **Distinct**, **Nulls**, **Sum**, **Average**, **Minimum** and **Maximum**.
4. Click **Calculate**. The result opens in a new tab.

To find the total per city, open `vw_orders_by_customer`, group by `city` and sum `total`. The screen warns you when the result is cut off or approximate.

## Charts {#graficos}
<!-- covers: gridChart -->

The **Chart** view (or **Chart...** in the menu) draws the loaded rows. Choose the **Chart type** (**Bars**, **Lines**, **Scatter** or **Pie**), the **Categories (X axis)** and the **Values (series)**. There is the **Table of the chart**, for reading the numbers, and **Save PNG...**.

![A bar chart](shot:chart)

The pie chart uses a single series and does not accept negative values; the scatter chart requires numbers on the X axis.

## Map {#mapa}
<!-- covers: gridMap -->

When the result has a spatial column, or latitude and longitude columns, the **Map** view draws the points and shapes. The map works without internet, with Natural Earth outlines, and lets you **Save PNG**. In **Layer** you choose **Longitude and latitude** or **Plane**. There is a limit on shapes and complexity, shown on the screen itself.

Spatial columns are read-only. DuckDB, Oracle, Db2 and Firebird do not draw geometries.
