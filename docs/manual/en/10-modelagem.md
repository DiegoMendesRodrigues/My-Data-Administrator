# Modeling and ER diagram {#modelagem}

The **Model** page shows the structure of a database: tables, columns, keys, foreign keys, indexes and constraints. Nothing is changed in the database. It applies to relational databases.

## Read the structure {#ler-estrutura}
<!-- covers: pageModel -->

1. Open a connection.
2. Go to **Tools** › **Model** (or **View model** in the menu of a table or of the **Tables** folder).
3. Choose the **Open connection** and, if you like, the **Schema (optional)**.
4. Click **Read structure**.

![The structure tree](shot:model-tree)

The **Read warnings** indicate what did not make it into the model. **Save model...** writes a `.mdamodel.json` file without address or password; **Open model...** reopens it later, even without a connection.

## ER diagram {#diagrama}
<!-- covers: zoomIn, zoomOut, zoomReset, pan -->

The **Diagram** view draws the tables and the relationships.

![The relationship diagram](shot:model-diagram)

- Drag to move, or use the arrows ({key:pan}).
- The mouse wheel, {key:zoomIn} and {key:zoomOut} control the zoom; {key:zoomReset} fits it to the screen.
- Click a table to select it; the tree follows and is the alternative for keyboard and screen reader.
- **Full screen** enlarges the diagram; Esc exits.
- **Export PNG**, **Export SVG** and **Export PDF** save the drawing.

## Generate DDL {#gerar-ddl}

Choose the database in **Generate DDL for** and click **Generate DDL**. The preview is not executed. When converting to another database, the application marks what has no equivalent as **Incompatible** or **Warning**.

## Data dictionary {#dicionario}

On the Model page, **Dictionary (Markdown)** or **Dictionary (HTML)** generates a document with the tables, columns, keys, indexes and constraints, without using AI.
