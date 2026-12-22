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
public sealed class RelationalMonitoringProvider(MonitorFlavor flavor) : IMonitoringProvider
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

    private static DatabaseCommand Read(string text) => new(text.Trim(), new Dictionary<string, object?>(), 30, true);
}
