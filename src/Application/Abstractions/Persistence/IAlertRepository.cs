using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>A local alert rule: a metric, a comparator, a limit and how long the condition must hold (ADR-MDA-045).</summary>
/// <param name="Id">Rule id.</param>
/// <param name="ConnectionId">The connection it watches.</param>
/// <param name="Metric">One of the metric names.</param>
/// <param name="Comparator"><c>gt</c> or <c>lt</c>.</param>
/// <param name="Threshold">The limit.</param>
/// <param name="WindowSeconds">How long the condition must hold before the rule fires (0 = at once).</param>
/// <param name="Enabled">Whether the rule is evaluated.</param>
/// <param name="Firing">Whether the rule is firing now.</param>
/// <param name="SilencedUntilUtc">While in the future, the rule does not fire anew.</param>
/// <param name="CreatedAtUtc">When it was created.</param>
/// <param name="Dismissed">The user dismissed this firing: it no longer counts in the status bar until the rule changes state.</param>
public sealed record AlertRule(
    Guid Id,
    ConnectionId ConnectionId,
    string Metric,
    string Comparator,
    double Threshold,
    int WindowSeconds,
    bool Enabled,
    bool Firing,
    DateTimeOffset? SilencedUntilUtc,
    DateTimeOffset CreatedAtUtc,
    bool Dismissed = false);

/// <summary>A change of state of a rule.</summary>
/// <param name="Id">Event id.</param>
/// <param name="RuleId">The rule.</param>
/// <param name="ConnectionId">The connection.</param>
/// <param name="Metric">The metric of the rule when it happened.</param>
/// <param name="State"><c>fired</c> or <c>resolved</c>.</param>
/// <param name="Value">The value that decided it.</param>
/// <param name="AtUtc">When it happened.</param>
public sealed record AlertEvent(long Id, Guid RuleId, ConnectionId ConnectionId, string Metric, string State, double Value, DateTimeOffset AtUtc);

/// <summary>Local storage of alert rules and their history (ADR-MDA-045). No SQL text, no object names.</summary>
public interface IAlertRepository
{
    /// <summary>Rules of a connection, or of all when <paramref name="connectionId"/> is <c>null</c>.</summary>
    Task<Result<IReadOnlyList<AlertRule>>> ListRulesAsync(ConnectionId? connectionId, CancellationToken cancellationToken);

    /// <summary>Adds a rule; fails when the connection does not exist.</summary>
    Task<Result<Unit>> AddRuleAsync(AlertRule rule, CancellationToken cancellationToken);

    /// <summary>Replaces the mutable fields of a rule (enabled, firing, silence); <c>NotFound</c> when it does not exist.</summary>
    Task<Result<Unit>> UpdateRuleAsync(AlertRule rule, CancellationToken cancellationToken);

    /// <summary>Removes a rule and its events.</summary>
    Task<Result<Unit>> DeleteRuleAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Records a change of state.</summary>
    Task<Result<Unit>> AddEventAsync(AlertEvent alertEvent, CancellationToken cancellationToken);

    /// <summary>Events, newest first, of a connection or of all.</summary>
    Task<Result<IReadOnlyList<AlertEvent>>> ListEventsAsync(ConnectionId? connectionId, int max, CancellationToken cancellationToken);

    /// <summary>How many rules are firing.</summary>
    Task<Result<int>> CountFiringAsync(CancellationToken cancellationToken);

    /// <summary>Removes events before <paramref name="olderThanUtc"/>, then the oldest beyond <paramref name="maxEntries"/>.</summary>
    Task<Result<int>> PurgeEventsAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken);
}
