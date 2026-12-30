# Edit data and transactions {#edicao-dados}

You change data in the grid of an open table, without writing SQL. Nothing is written unless you ask.

## When the grid is editable {#quando-editar}

A row is identified by the primary key or, failing that, by a unique index without null values. The following are read-only:

- tables without a key
- views
- connections marked as **Read-only**

The result of a `SELECT` typed in the editor is not edited directly: open the table with **Open data**.

## Change a cell {#editar-celula}
<!-- covers: editCell -->

1. Double-click the cell, press {key:editCell} or use **Edit cell**. The value goes to the **Value** panel.
2. Change the value. Enter applies, Esc reverts.
3. Click **Save** in the footer (or **Cancel** to discard).

**Set NULL** writes an empty value. Numbers and dates use the ISO format, for example `1234.50` and `2026-12-20T08:30:00`. Dates in day/month format are refused. Binaries of up to 8 KiB are edited in hexadecimal.

Changing a key column asks for confirmation, because other tables may be changed along with it (or the write may be refused).

## Add, duplicate and delete rows {#linhas}

In the footer: **Add row**, **Duplicate row** and **Delete row**. In a new row, an empty field uses the column default.

![The form of a row](shot:row-edit)

The row form has **Save changes**, which writes immediately (in production it still asks for confirmation). Deleting opens a window with the question; once confirmed, it erases that row.

## Paste several cells {#colar-celulas}

Copy a block from a spreadsheet, select the first cell and use **Paste** (or Ctrl+V). It is all or nothing: if a column cannot be edited, nothing is pasted. The rows go into the **Pending changes** list for you to check.

With pending changes, paging, sorting, filters and closing are blocked until you save or discard.

## How writing works {#gravacao}

When you save, the application writes everything in one transaction. Each command must affect exactly one row. If someone else changed or removed the row after you read it, nothing is written: refresh and redo it.

If the connection drops right at the moment of writing, the application warns you that the outcome cannot be known. Check the data before trying again.

## Manual transaction {#transacao}
<!-- covers: toggleAutoCommit, commitTransaction, rollbackTransaction -->

By default **Auto-commit** is on: each command is committed immediately. To group several commands:

1. Turn off **Auto-commit** (on the editor bar, or **SQL Editor** › **Toggle auto-commit**).
2. If you like, choose the **Isolation level** (the default is the server's).
3. Execute your commands.
4. Click **Commit** to write, or **Rollback** to discard (also in **SQL Editor** › **Commit transaction** and **Roll back transaction**).

```sql
UPDATE products SET stock = stock - 2 WHERE id = 3;
INSERT INTO order_items (order_id, product_id, quantity, price) VALUES (20, 3, 2, 32.00);
```

The screen shows how many changes are open and for how long, because the transaction can hold locks on the server. When closing the session, choose **Commit and close** or **Roll back and close**. With auto-commit off, use the buttons, not a typed `COMMIT`. Some servers commit the transaction by themselves when executing certain commands (such as structure commands in MySQL); the application warns you.

While a transaction is open, actions that write outside the editor are refused.
