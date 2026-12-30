# SQL editor {#editor-sql}

The SQL editor is the area where you write and execute commands in a session. It has syntax highlighting, several tabs and results below the text.

![The SQL editor with a result](shot:editor-results)

## Open an editor {#abrir-editor}
<!-- covers: newScript -->

Use **SQL Editor** › **New SQL editor** ({key:newScript}), the **+** button next to the tabs or the **SQL editor** item in the connection menu. With no open connection, the application takes you to the list of connections.

## Execute commands {#executar}
<!-- covers: execute, executeScript, executeNewResult, cancelExecution -->

Example with the demo database:

```sql
SELECT c.name, c.city, o.order_date, o.total
  FROM customers c
  JOIN orders o ON o.customer_id = c.id
 ORDER BY o.total DESC;
```

- **Execute** ({key:execute}) runs the selection or, with no selection, the statement where the cursor is.
- **Execute script** ({key:executeScript}) runs the selection or the whole text.
- In the context menu of the editor, **Execute** › **SQL query in a new tab** ({key:executeNewResult}) opens the result separately, keeping the previous ones.
- **Cancel execution** ({key:cancelExecution}) interrupts the running command.

The statements of a script run one by one, in the same session. Execution stops at the first failure and does not open a transaction by itself. Each statement produces a result (**Result 1**, **Result 2**...) or a count of affected rows. Each result shows at most the first rows and says when there are more.

A session runs one operation at a time: while one tab is executing, the others cannot execute.

Commands that change data in production or that delete something ask for confirmation first. See [Confirmations](#confirmacoes).

## Tabs and files {#abas-arquivos}
<!-- covers: openScript, save, saveAs, closeEditorTab, nextTab, previousTab -->

Each tab has its own text, file, results and state.

- **Open script…** ({key:openScript}) opens a `.sql` file.
- **Save** ({key:save}) and **Save as…** ({key:saveAs}) write the text.
- **Close tab** of the editor ({key:closeEditorTab}); if there are changes, the application asks whether to save or discard them.
- **Next editor tab** ({key:nextTab}) and **Previous editor tab** ({key:previousTab}).

Files are read and written in UTF-8, preserving the BOM and line endings. A file that is not valid UTF-8 is read as Latin-1, with a warning, and saved that way.

## Editor context menu {#menu-editor}
<!-- covers: renameScript, revertScript, importScript, exportScript -->

Right-click the text. The menu brings **Execute**, **Explain plan**, **File**, **Format** and **SQL assistant**, besides cut, copy, paste and **Select All**.

In the **File** submenu:

- **Rename the SQL script** ({key:renameScript})
- **Revert**: discards the changes and goes back to the saved text, after confirmation
- **Import a SQL script** ({key:importScript})
- **Export the SQL script**

## Format the text {#formatar}
<!-- covers: formatSql, upperCase, lowerCase, removeSpaces, trimStart, trimEnd, commentLines, uncommentLines, editorSelectAll -->

In the **Format** submenu (applies to the selection):

- **Format SQL** ({key:formatSql}): tidies up words and spaces
- **To upper case** ({key:upperCase}) and **To lower case** ({key:lowerCase})
- **Remove spaces**, **Remove leading spaces** and **Remove trailing spaces**
- **Comment the line** and **Uncomment into SQL**

**Select All** ({key:editorSelectAll}) marks the whole text.

## Find and replace {#localizar}
<!-- covers: find, findNext, findPrevious -->

{key:find} opens the search panel. {key:findNext} goes to the next match and {key:findPrevious} to the previous one. The panel lets you **Match case**, **Match whole words**, **Use regular expressions** and replace.

## Multiple cursors and column selection {#cursores}
<!-- covers: addNextOccurrence, selectAllOccurrences, addCursorClick, columnSelection -->

- **Select the next occurrence** ({key:addNextOccurrence}) of the selected word.
- **Select all occurrences** ({key:selectAllOccurrences}).
- {key:addCursorClick} adds a cursor; Esc goes back to a single one.
- **Column selection** ({key:columnSelection}), or Alt while dragging the mouse.

## Autocomplete {#autocompletar}
<!-- covers: complete -->

Press {key:complete} to see suggestions: words of the dialect, tables and, after `table.`, columns. There are no suggestions inside quoted texts or comments.

## Code templates {#modelos-codigo}
<!-- covers: codeSnippets -->

A code template writes a ready-made command from an abbreviation. Type the abbreviation and press Tab, or use the suggestion. The built-in ones are: `sel`, `selw`, `cnt`, `grp`, `jn`, `lj`, `ins`, `upd`, `del` and `ct`. Use Tab to move through the fields of the template. The template only writes text, it never executes.

![The code templates window](shot:snippets)

Open the window in **SQL Editor** › **Code templates...** (also in Preferences). It offers **New**, **Duplicate**, **Save**, **Delete**, **Import...** and **Export...** (JSON file). In the **Command** field, use `${name}` for a field and `${cursor}` for the final position. The built-in templates can be turned off (**Offer in the editor**) or duplicated, but not changed. Do not keep passwords in them: the text is stored without encryption.

## Parameters and variables {#parametros}

A script can ask for values at execution time:

```sql
SELECT * FROM orders WHERE customer_id = :customer AND total > :minimum;
SELECT * FROM ${table};
```

`:name` is a parameter, sent separately from the SQL. `${name}` is a piece of text written into the SQL before executing, with no protection against injection. The **Script values** window asks for the values, shows the **SQL that will run** and saves nothing: the values stay in memory only. ODBC connections do not accept `:name`.

## Drafts and large documents {#rascunhos}

In the **Full text** history mode, the application keeps the tabs of each connection and restores them when you open the session again. Texts with passwords are not kept.

Very large documents open without highlighting, with a warning. A giant line makes the editor read-only; the **Break into lines** button helps.

## Generate UUID {#uuid}
<!-- covers: generateUuid -->

**Tools** › **Generate UUID** ({key:generateUuid}) writes an identifier into the field, editor or cell you were in; with no such place, it copies it to the clipboard.

## Move between areas {#regioes}
<!-- covers: nextRegion, previousRegion -->

{key:nextRegion} moves the focus from the explorer to the editor and to the results; {key:previousRegion} goes back. It is useful for working with the keyboard.
