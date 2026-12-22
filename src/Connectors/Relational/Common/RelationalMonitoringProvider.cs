using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>The server views a <see cref="RelationalMonitoringProvider"/> reads.</summary>
public enum MonitorFlavor
{
    /// <summary><c>pg_stat_activity</c> and <c>pg_blocking_pids</c>.</summary>
    PostgreSql,

    /// <summary><c>sys.dm_exec_sessions</c>, <c>sys.dm_exec_requests</c> and <c>KILL</c>.</summary>
    SqlServer,

    /// <summary><c>information_schema.PROCESSLIST</c> and <c>sys.innodb_lock_waits</c>.</summary>
    MySql,

    /// <summary><c>information_schema.PROCESSLIST</c> and <c>information_schema.INNODB_LOCK_WAITS</c>.</summary>
    MariaDb,
}

/// <summary>Sessions, locks and ending a session for the PostgreSQL, SQL Server and MySQL/MariaDB families (ADR-MDA-042).</summary>
/// <param name="flavor">Which views to read.</param>
/// <param name="singleDatabase">Azure SQL Database: there is no <c>sys.master_files</c>, so the size is the one of the connected database.</param>
public sealed class RelationalMonitoringProvider(MonitorFlavor flavor, bool singleDatabase = false) : IMonitoringProvider
{
    private const int MaxRows = 500;

    /// <inheritdoc />
    public string Origin => "server";

    /// <inheritdoc />
    public DatabaseCommand BuildSessionsCommand() => Read(flavor switch
    {
        MonitorFlavor.PostgreSql => $"""
            SELECT pid::text AS session_id, usename AS user_name, datname AS database_name, host(client_addr) AS client_host, state AS state,
                   EXTRACT(EPOCH FROM (now() - COALESCE(query_start, backend_start)))::bigint AS duration_seconds,
                   concat_ws(':', wait_event_type, wait_event) AS wait_event, left(query, 1000) AS query_text,
                   (pid = pg_backend_pid())::int AS is_current
            FROM pg_stat_activity WHERE backend_type = 'client backend'
            ORDER BY duration_seconds DESC NULLS LAST LIMIT {MaxRows}
            """,
        MonitorFlavor.SqlServer => $"""
            SELECT TOP {MaxRows} CAST(s.session_id AS varchar(20)) AS session_id, s.login_name AS user_name, DB_NAME(s.database_id) AS database_name,
                   s.host_name AS client_host, s.status AS state,
                   DATEDIFF_BIG(SECOND, COALESCE(r.start_time, s.last_request_start_time), GETDATE()) AS duration_seconds,
                   r.wait_type AS wait_event, LEFT(t.text, 1000) AS query_text, CASE WHEN s.session_id = @@SPID THEN 1 ELSE 0 END AS is_current
            FROM sys.dm_exec_sessions s
            LEFT JOIN sys.dm_exec_requests r ON r.session_id = s.session_id
            OUTER APPLY sys.dm_exec_sql_text(r.sql_handle) t
            WHERE s.is_user_process = 1 ORDER BY duration_seconds DESC
            """,
        _ => $"""
            SELECT CAST(ID AS CHAR) AS session_id, `USER` AS user_name, DB AS database_name, HOST AS client_host, COMMAND AS state,
                   `TIME` AS duration_seconds, `STATE` AS wait_event, LEFT(INFO, 1000) AS query_text, IF(ID = CONNECTION_ID(), 1, 0) AS is_current
            FROM information_schema.PROCESSLIST ORDER BY `TIME` DESC LIMIT {MaxRows}
            """,
    });

    /// <inheritdoc />
    public DatabaseCommand BuildLocksCommand() => Read(flavor switch
    {
        MonitorFlavor.PostgreSql => $"""
            SELECT blocked.pid::text AS blocked_id, bp.pid::text AS blocking_id,
                   EXTRACT(EPOCH FROM (now() - blocked.query_start))::bigint AS wait_seconds,
                   concat_ws(':', blocked.wait_event_type, blocked.wait_event) AS lock_mode, NULL::text AS object_name,
                   left(blocked.query, 1000) AS blocked_query
            FROM pg_stat_activity blocked
            CROSS JOIN LATERAL unnest(pg_blocking_pids(blocked.pid)) AS bp(pid)
            ORDER BY wait_seconds DESC NULLS LAST LIMIT {MaxRows}
            """,
        MonitorFlavor.SqlServer => $"""
            SELECT TOP {MaxRows} CAST(r.session_id AS varchar(20)) AS blocked_id, CAST(r.blocking_session_id AS varchar(20)) AS blocking_id,
                   r.wait_time / 1000 AS wait_seconds, r.wait_type AS lock_mode, r.wait_resource AS object_name, LEFT(t.text, 1000) AS blocked_query
            FROM sys.dm_exec_requests r OUTER APPLY sys.dm_exec_sql_text(r.sql_handle) t
            WHERE r.blocking_session_id <> 0 ORDER BY r.wait_time DESC
            """,
        MonitorFlavor.MySql => $"""
            SELECT CAST(waiting_pid AS CHAR) AS blocked_id, CAST(blocking_pid AS CHAR) AS blocking_id, wait_age_secs AS wait_seconds,
                   waiting_lock_mode AS lock_mode, locked_table AS object_name, LEFT(waiting_query, 1000) AS blocked_query
            FROM sys.innodb_lock_waits ORDER BY wait_age_secs DESC LIMIT {MaxRows}
            """,
        _ => $"""
            SELECT CAST(rt.trx_mysql_thread_id AS CHAR) AS blocked_id, CAST(bt.trx_mysql_thread_id AS CHAR) AS blocking_id,
                   TIMESTAMPDIFF(SECOND, rt.trx_wait_started, NOW()) AS wait_seconds, w.requested_lock_id AS lock_mode,
                   NULL AS object_name, LEFT(rt.trx_query, 1000) AS blocked_query
            FROM information_schema.INNODB_LOCK_WAITS w
            JOIN information_schema.INNODB_TRX rt ON rt.trx_id = w.requesting_trx_id
            JOIN information_schema.INNODB_TRX bt ON bt.trx_id = w.blocking_trx_id
            ORDER BY wait_seconds DESC LIMIT {MaxRows}
            """,
    });

    /// <inheritdoc />
    public DatabaseCommand BuildMetricsCommand() => Read(flavor switch
    {
        MonitorFlavor.PostgreSql => """
            SELECT 'connections' AS metric, count(*)::float8 AS value, 'instantaneous' AS granularity FROM pg_stat_activity WHERE backend_type = 'client backend'
            UNION ALL SELECT 'active_sessions', count(*)::float8, 'instantaneous' FROM pg_stat_activity WHERE backend_type = 'client backend' AND state = 'active'
            UNION ALL SELECT 'transactions_total', COALESCE(sum(xact_commit + xact_rollback), 0)::float8, 'cumulative' FROM pg_stat_database
            UNION ALL SELECT 'cache_hit_ratio', COALESCE(100.0 * sum(blks_hit) / NULLIF(sum(blks_hit + blks_read), 0), 0)::float8, 'cumulative' FROM pg_stat_database
            UNION ALL SELECT 'database_size_bytes', COALESCE(sum(pg_database_size(oid)), 0)::float8, 'instantaneous' FROM pg_database
                WHERE NOT datistemplate AND (has_database_privilege(oid, 'CONNECT') OR pg_has_role('pg_read_all_stats', 'USAGE'))
            """,
        MonitorFlavor.SqlServer => $"""
            SELECT 'connections' AS metric, CAST(COUNT(*) AS float) AS value, 'instantaneous' AS granularity FROM sys.dm_exec_sessions WHERE is_user_process = 1
            UNION ALL SELECT 'active_sessions', CAST(COUNT(*) AS float), 'instantaneous' FROM sys.dm_exec_requests r
                JOIN sys.dm_exec_sessions s ON s.session_id = r.session_id WHERE s.is_user_process = 1 AND r.session_id <> @@SPID
            UNION ALL SELECT 'transactions_total', CAST(cntr_value AS float), 'cumulative' FROM sys.dm_os_performance_counters
                WHERE RTRIM(counter_name) = 'Transactions/sec' AND RTRIM(instance_name) = '_Total' AND object_name LIKE '%:Databases%'
            UNION ALL SELECT 'cache_hit_ratio', CAST(100.0 * a.cntr_value / NULLIF(b.cntr_value, 0) AS float), 'cumulative' FROM sys.dm_os_performance_counters a
                JOIN sys.dm_os_performance_counters b ON a.object_name = b.object_name
                WHERE RTRIM(a.counter_name) = 'Buffer cache hit ratio' AND RTRIM(b.counter_name) = 'Buffer cache hit ratio base' AND a.object_name LIKE '%:Buffer Manager%'
            UNION ALL SELECT 'database_size_bytes', CAST(SUM(CAST(size AS bigint)) * 8192 AS float), 'instantaneous' FROM {(singleDatabase ? "sys.database_files" : "sys.master_files")}
            """,
        _ => $"""
            SELECT 'connections' AS metric, CAST(COUNT(*) AS DOUBLE) AS value, 'instantaneous' AS granularity FROM information_schema.PROCESSLIST
            UNION ALL SELECT 'active_sessions', CAST(COUNT(*) AS DOUBLE), 'instantaneous' FROM information_schema.PROCESSLIST WHERE COMMAND <> 'Sleep' AND ID <> CONNECTION_ID()
            UNION ALL SELECT 'transactions_total', CAST(SUM(VARIABLE_VALUE) AS DOUBLE), 'cumulative' FROM {StatusTable}
                WHERE VARIABLE_NAME IN ('Com_commit', 'Com_rollback')
            UNION ALL SELECT 'cache_hit_ratio', CAST(100 * (1 - SUM(CASE WHEN VARIABLE_NAME = 'Innodb_buffer_pool_reads' THEN VARIABLE_VALUE END)
                / NULLIF(SUM(CASE WHEN VARIABLE_NAME = 'Innodb_buffer_pool_read_requests' THEN VARIABLE_VALUE END), 0)) AS DOUBLE), 'cumulative' FROM {StatusTable}
                WHERE VARIABLE_NAME IN ('Innodb_buffer_pool_reads', 'Innodb_buffer_pool_read_requests')
            UNION ALL SELECT 'database_size_bytes', CAST(COALESCE(SUM(data_length + index_length), 0) AS DOUBLE), 'instantaneous' FROM information_schema.TABLES
            """,
    });

    /// <inheritdoc />
    public DatabaseCommand BuildTopQueriesCommand() => Read(flavor switch
    {
        MonitorFlavor.PostgreSql => """
            SELECT left(query, 1000) AS query_text, calls AS calls, total_exec_time AS total_ms, mean_exec_time AS mean_ms, rows AS row_count
            FROM pg_stat_statements ORDER BY total_exec_time DESC LIMIT 50
            """,
        MonitorFlavor.SqlServer => """
            SELECT TOP 50 LEFT(t.text, 1000) AS query_text, s.execution_count AS calls, s.total_elapsed_time / 1000.0 AS total_ms,
                   s.total_elapsed_time / 1000.0 / NULLIF(s.execution_count, 0) AS mean_ms, s.total_rows AS row_count
            FROM sys.dm_exec_query_stats s CROSS APPLY sys.dm_exec_sql_text(s.sql_handle) t ORDER BY s.total_elapsed_time DESC
            """,
        _ => """
            SELECT LEFT(DIGEST_TEXT, 1000) AS query_text, COUNT_STAR AS calls, SUM_TIMER_WAIT / 1000000000 AS total_ms,
                   AVG_TIMER_WAIT / 1000000000 AS mean_ms, SUM_ROWS_SENT AS row_count
            FROM performance_schema.events_statements_summary_by_digest WHERE DIGEST_TEXT IS NOT NULL ORDER BY SUM_TIMER_WAIT DESC LIMIT 50
            """,
    });

    private static readonly HashSet<string> Plannable = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT", "WITH", "VALUES", "TABLE", "INSERT", "UPDATE", "DELETE", "REPLACE", "MERGE",
    };

    /// <inheritdoc />
    public Result<PlanScript> BuildPlanScript(string statement)
    {
        var text = (statement ?? string.Empty).Trim().TrimEnd(';').Trim();
        if (text.Length == 0)
        {
            return Error.Validation("monitor.plan_empty", "There is no statement to explain.");
        }

        if (flavor == MonitorFlavor.SqlServer)
        {
            return new PlanScript([Plain("SET SHOWPLAN_TEXT ON")], Plain(text), [Plain("SET SHOWPLAN_TEXT OFF")]);
        }

        // EXPLAIN without ANALYZE: the server only plans, it never runs the statement. The text must start with a statement that can be
        // planned, because an option in front of it ("ANALYZE DELETE ...", "(ANALYZE) DELETE ...") would make the server run it.
        var start = text.AsSpan().TrimStart("( \t\r\n");
        var length = 0;
        while (length < start.Length && (char.IsLetterOrDigit(start[length]) || start[length] == '_'))
        {
            length++;
        }

        if (!Plannable.Contains(start[..length].ToString()))
        {
            return Error.Validation("monitor.plan_not_plannable", "Only SELECT, WITH, VALUES, TABLE, INSERT, UPDATE, DELETE, REPLACE and MERGE can be explained.");
        }

        return new PlanScript([], Plain("EXPLAIN " + text), []);
    }

    /// <inheritdoc />
    public DatabaseCommand? BuildIndexFindingsCommand() => flavor switch
    {
        MonitorFlavor.PostgreSql => Read("""
            SELECT 'unused' AS kind, s.schemaname || '.' || s.indexrelname AS object_name, 'on ' || s.relname AS detail, s.idx_scan::float8 AS evidence
            FROM pg_stat_user_indexes s JOIN pg_index i ON i.indexrelid = s.indexrelid
            WHERE s.idx_scan = 0 AND NOT i.indisunique AND NOT i.indisprimary ORDER BY pg_relation_size(s.indexrelid) DESC LIMIT 100
            """),
        MonitorFlavor.SqlServer => Read("""
            SELECT TOP 100 'missing' AS kind, d.statement AS object_name,
                   'equality: ' + ISNULL(d.equality_columns, '') + '; inequality: ' + ISNULL(d.inequality_columns, '') + '; include: ' + ISNULL(d.included_columns, '') AS detail,
                   CAST(g.avg_user_impact * (g.user_seeks + g.user_scans) AS float) AS evidence
            FROM sys.dm_db_missing_index_details d
            JOIN sys.dm_db_missing_index_groups mg ON mg.index_handle = d.index_handle
            JOIN sys.dm_db_missing_index_group_stats g ON g.group_handle = mg.index_group_handle
            ORDER BY evidence DESC
            """),
        MonitorFlavor.MySql => Read("""
            SELECT 'unused' AS kind, CONCAT(object_schema, '.', object_name) AS object_name, CONCAT('index ', index_name) AS detail, CAST(0 AS DOUBLE) AS evidence
            FROM sys.schema_unused_indexes LIMIT 100
            """),
        _ => null,
    };

    private string StatusTable => flavor == MonitorFlavor.MariaDb ? "information_schema.GLOBAL_STATUS" : "performance_schema.global_status";

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildKillCommand(string targetSessionId)
    {
        if (string.IsNullOrEmpty(targetSessionId) || targetSessionId.Length > 18 || !targetSessionId.All(char.IsAsciiDigit)
            || !long.TryParse(targetSessionId, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) || id <= 0)
        {
            return Error.Validation("monitor.session_id_invalid", "The session id must be a positive number.");
        }

        var text = flavor == MonitorFlavor.PostgreSql ? $"SELECT pg_terminate_backend({id})" : $"KILL {id}";
        return new DatabaseCommand(text, new Dictionary<string, object?>(), 30, false);
    }

    private static DatabaseCommand Plain(string text) => new(text, new Dictionary<string, object?>(), 30, true);

    private static DatabaseCommand Read(string text) => new(text.Trim(), new Dictionary<string, object?>(), 30, true);
}
