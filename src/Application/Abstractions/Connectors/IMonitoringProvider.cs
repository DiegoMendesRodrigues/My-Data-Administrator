using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// The server-side queries that show who is connected, who blocks whom and that end a session (RF-MDA-050, ADR-MDA-042).
/// A connector that has no such view returns <c>null</c> from <see cref="IDatabaseConnector.Monitoring"/>. The column names
/// are fixed so the application layer can read every dialect the same way.
/// </summary>
public interface IMonitoringProvider
{
    /// <summary>Where the numbers come from: <c>server</c> (the DBMS's own views), the only origin of the relational connectors.</summary>
    string Origin { get; }

    /// <summary>
    /// A read of the open sessions with the columns <c>session_id</c>, <c>user_name</c>, <c>database_name</c>, <c>client_host</c>,
    /// <c>state</c>, <c>duration_seconds</c>, <c>wait_event</c>, <c>query_text</c> (cut to 1000 characters) and <c>is_current</c>
    /// (1 for the session that runs this command).
    /// </summary>
    DatabaseCommand BuildSessionsCommand();

    /// <summary>
    /// A read of the waits caused by another session with the columns <c>blocked_id</c>, <c>blocking_id</c>, <c>wait_seconds</c>,
    /// <c>lock_mode</c>, <c>object_name</c> and <c>blocked_query</c>.
    /// </summary>
    DatabaseCommand BuildLocksCommand();

    /// <summary>
    /// A read of the server's counters, one row per metric with the columns <c>metric</c> (<c>connections</c>, <c>active_sessions</c>,
    /// <c>transactions_total</c>, <c>cache_hit_ratio</c>, <c>database_size_bytes</c>), <c>value</c> (a number) and <c>granularity</c>
    /// (<c>instantaneous</c> or <c>cumulative</c>, see ADR-MDA-042). A metric the server cannot give is left out.
    /// </summary>
    DatabaseCommand BuildMetricsCommand();

    /// <summary>The command that ends a session; fails when the id is not a plain positive number.</summary>
    Result<DatabaseCommand> BuildKillCommand(string targetSessionId);
}
