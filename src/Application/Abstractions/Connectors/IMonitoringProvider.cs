using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>The steps to read the plan of a statement without running it.</summary>
/// <param name="Before">Commands sent first (for example turning the plan mode on).</param>
/// <param name="Plan">The command whose first result set is the plan.</param>
/// <param name="After">Commands sent at the end, even when the plan failed or was cancelled.</param>
public sealed record PlanScript(IReadOnlyList<DatabaseCommand> Before, DatabaseCommand Plan, IReadOnlyList<DatabaseCommand> After);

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
    /// A second read for the waits, which may fail without losing the first one (another view, another permission): the same
    /// columns plus <c>notice</c>; a row with no ids only says why the waits may be incomplete. <c>null</c> when there is none.
    /// </summary>
    DatabaseCommand? BuildExtraLocksCommand() => null;

    /// <summary>
    /// A read of the server's counters, one row per metric with the columns <c>metric</c> (<c>connections</c>, <c>active_sessions</c>,
    /// <c>transactions_total</c>, <c>cache_hit_ratio</c>, <c>database_size_bytes</c>), <c>value</c> (a number) and <c>granularity</c>
    /// (<c>instantaneous</c> or <c>cumulative</c>, see ADR-MDA-042). A metric the server cannot give is left out.
    /// </summary>
    DatabaseCommand BuildMetricsCommand();

    /// <summary>
    /// A read of the statements that cost the most, from the server's own statistics (an extension or a view that may be off),
    /// with the columns <c>query_text</c> (cut to 1000 characters), <c>calls</c>, <c>total_ms</c>, <c>mean_ms</c> and
    /// <c>row_count</c>. The numbers are cumulative since the statistics were created or reset.
    /// </summary>
    DatabaseCommand BuildTopQueriesCommand();

    /// <summary>
    /// The commands that show the plan of one statement <b>without running it</b> (never <c>ANALYZE</c>): the setup, the command
    /// that returns the plan and the cleanup (always sent). Fails when the dialect cannot do it.
    /// </summary>
    Result<PlanScript> BuildPlanScript(string statement);

    /// <summary>
    /// A read of the index findings the server itself gives evidence for, with the columns <c>kind</c> (<c>unused</c> or <c>missing</c>),
    /// <c>object_name</c>, <c>detail</c> and <c>evidence</c> (a number: scans, impact...); <c>null</c> when the server has no such view.
    /// </summary>
    DatabaseCommand? BuildIndexFindingsCommand();

    /// <summary>The command that ends a session; fails when the id is not a plain positive number.</summary>
    Result<DatabaseCommand> BuildKillCommand(string targetSessionId);
}
