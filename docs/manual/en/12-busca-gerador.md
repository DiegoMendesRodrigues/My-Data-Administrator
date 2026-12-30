# Search the database and generate data {#busca-gerador}

Two tools for relational databases (search also in MongoDB).

## Search the database {#buscar}
<!-- covers: searchDatabase -->

**Tools** › **Search the database...** (or the menu of the connection or database) searches the whole database. The search uses a session of its own, only reads and does not store the term or the snippets.

![Searching the database](shot:search)

**Objects** tab: type the **Text to look for** and click **Search**. It looks for names of tables, columns, views, routines, indexes and triggers; check **Also search the text of definitions** to look at the content. Double-click, or Enter, locates the object in the explorer.

**Data** tab: looks for the text in the rows. Choose the **Schema**, check whether to include numbers, dates and UUID, click **See what will be read** and then **Start search**. Double-click opens the table filtered by the column found.

Example: searching for `Wind` on the Data tab of the demo database finds the customer South Wind Bookstore.

The search is not case-sensitive. There are limits (per table, in total and on time); what was left out appears in **Not searched**. In production, the search reads whole tables and may weigh on the server. In MongoDB, only the fields of a sample are searched.

## Generate fictitious data {#gerador}
<!-- covers: generateData -->

**Generate fictitious data...** (**Tools** menu or table menu) inserts made-up rows, useful for testing. It only inserts, never changes or deletes.

![The fictitious data generator](shot:data-generator)

1. **Tables and quantity**: set the **Rows** and the **Seed** (the same seed generates the same data). Referenced tables are included automatically.
2. **Generators**: for each column choose name, email, city, postal code, number, date, list of values, **Leave out** and others; set the percentage of **Nulls (%)**.
3. **Preview**: nothing is written.
4. **Confirmation**: click **Write the rows** or **Do not write**.
5. **Report**: can be saved.

Use **Next**, **Back** and **Close**. The generated CPF and CNPJ (Brazilian taxpayer numbers) are invalid on purpose; phone numbers may really exist. `CHECK` constraints are not interpreted and the database may refuse rows. Read-only connections do not write, and in production the warning is strong. There is no way to undo it afterwards.
