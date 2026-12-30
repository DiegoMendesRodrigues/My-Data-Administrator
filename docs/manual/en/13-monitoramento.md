# Monitoring: sessions, queries and alerts {#monitoramento}

These pages work with PostgreSQL, SQL Server, MySQL and MariaDB (and services based on them, with permission limitations). The data comes from the server itself.

## Sessions and locks {#sessoes}
<!-- covers: sessions -->

**Database** › **Sessions** ({key:sessions}) shows who is connected to the server and who is blocking whom.

- Click **Refresh**, or check **Refresh every 5 s**.
- The **Open sessions** table shows user, database, client, state, duration, wait and statement.
- **Lock waits** shows the lock tree (**Show as a list** changes the view).
- **End session** asks for confirmation (**End anyway** or **Keep**) and is recorded in the audit. The session of the application itself is marked and cannot be ended.

If the user cannot read the locks, the session list remains and the screen explains why.

## Metrics {#metricas}
<!-- covers: pageMetrics -->

**Tools** › **Monitoring** shows charts of open connections, active sessions, transactions per second, cache hits and database size. Choose the connection and the **Period** (from 15 minutes to 7 days). Hover the mouse to see the value at a given time.

Collection happens every 30 seconds while the connection is open (or use **Collect now**). The data stays only on this computer, for 7 days.

## Queries, plans and indexes {#consultas}
<!-- covers: pageQueries -->

**Tools** › **Queries** helps you find out what makes the database slow.

![The queries and plans page](shot:queries-plan)

- **Costliest**: click **Load**. The numbers are accumulated by the server. PostgreSQL requires the `pg_stat_statements` extension; MySQL and MariaDB require `performance_schema`.
- **Plan**: write a statement and click **Show plan**. The statement is not executed.
- **Indexes**: notes on indexes that may be missing or redundant.

## Explain the plan in the editor {#explicar-plano}
<!-- covers: explainPlan -->

In the editor, **Explain plan** ({key:explainPlan}), available in the **SQL Editor** menu, in the side bar of the editor and in the context menu, opens the **Plan** tab with the steps in a tree, the most expensive step and the **Original text**. It works in PostgreSQL, SQL Server, MySQL, MariaDB, SQLite and DuckDB.

```sql
SELECT * FROM orders WHERE customer_id = 1;
```

On the plan tab:

- **Graph**: shows the steps in boxes.
- **Copy original plan**.
- **Keep for comparison** and **Compare with the kept one**: compare before and after creating an index.
- **Run and measure** (reads, except in SQLite): asks first, really executes and rolls back the transaction. Effects outside it are not undone, and in production the warning is strong.

## Alerts {#alertas}
<!-- covers: pageAlerts -->

**Tools** › **Alerts** warns you when a measurement goes past the limit.

1. Choose the connection, the **Metric**, the **Condition** (**greater than** or **less than**), the **Limit** and the **Window (minutes)**.
2. Click **Add rule**.

Each rule can be turned on, turned off, **Silence 1 h** or deleted. Triggered alerts appear in the status bar, where you can dismiss them. The **History** shows when they triggered and returned to normal. Evaluation only runs while the application is open and the connection is active; nothing is sent by email.
