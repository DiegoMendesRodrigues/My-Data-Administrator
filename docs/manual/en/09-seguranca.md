# Security: confirmations, read-only, audit and history {#seguranca}

The application helps avoid accidents. The final authorization always belongs to the database: for production, use a user with the minimum permissions.

## Confirmations {#confirmacoes}

Before running, the application analyzes the command:

- `DROP`, `TRUNCATE`, `DELETE` or `UPDATE` without `WHERE` and `ALTER ... DROP` ask for confirmation in any environment.
- On **Production** connections, commands that change data or structure, administrative ones and those that could not be classified also ask for confirmation.
- Reads go straight through.

```sql
DELETE FROM order_items;
```

![The confirmation request](shot:confirmation)

A warning appears at the top of the tab. Click **Run anyway** or **Cancel**. The confirmation is valid once, for a short time and only for that text; if you cancel, nothing is sent to the server.

## Read-only {#somente-leitura}

Check **Read-only** on the **Advanced** tab of the connection. The application blocks everything that is not a read, and each database also applies its own protection. In ODBC, the only protection is the analysis of the command.

## Audit {#auditoria}
<!-- covers: pageAudit -->

**Tools** › **Audit** records what changed, or tried to change, the databases: operations, blocks and confirmations. Reads are not included. The SQL text and the values are never stored, only a verification code.

![The audit page](shot:audit)

Filter by connection and by outcome. The list shows **Date and time**, **Connection**, **Operation**, **Target**, **Outcome** and **Details**, with 50 records per page (**Previous** and **Next**).

In **Audit trail** you turn **Record audit events** on or off and set the **Retention (days)** and the **Most events kept** (default: on, 7 days, 1,500). There is also a button to clear it, with confirmation.

## Command history {#historico}
<!-- covers: pageHistory -->

**Tools** › **History** shows what you executed, with success, failure, cancellation or block.

![The command history](shot:history)

- Filter by **Connection**.
- **Open in editor** appends the text to the editor of an open session of the connection, without executing it.
- **Delete** erases one entry; **Clear history** erases everything, with confirmation.

In **History settings**, choose the **Mode**:

- **Full text** (default): stores the text, except what seems to contain passwords.
- **Metadata only**: stores date, duration, outcome and a code of the command.
- **Off**: stores nothing, and editor drafts are not saved.

Also set the **Retention (days)** and the **Maximum entries** (default: 90 days and 10,000) and click **Save settings**. Very long texts are cut off. The history stays only on your computer.
