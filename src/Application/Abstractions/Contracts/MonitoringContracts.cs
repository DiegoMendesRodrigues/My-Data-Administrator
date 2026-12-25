namespace MyDataAdministrator.Application.Contracts.Monitoring;

/// <summary>How a number was measured: when and where, so the interface never shows an average as if it were a point (ADR-MDA-042).</summary>
public static class MonitorGranularity
{
    /// <summary>Read at the moment of the request.</summary>
    public const string Instantaneous = "instantaneous";

    /// <summary>Accumulated since the server started or the counters were reset.</summary>
    public const string Cumulative = "cumulative";

    /// <summary>Sampled by this application at an interval.</summary>
    public const string Sampled = "sampled";
}

/// <summary>One open session of the server.</summary>
/// <param name="Id">The server's id of the session (a plain number as text).</param>
/// <param name="User">Login.</param>
/// <param name="Database">Database it is using, if any.</param>
/// <param name="Host">Client host, if the server says.</param>
/// <param name="State">State as the server reports it.</param>
/// <param name="DurationSeconds">How long the current request (or the connection) has lasted, if known.</param>
/// <param name="WaitEvent">What it waits for, if anything.</param>
/// <param name="QueryText">The current statement, cut to 1000 characters; may carry literals, so it is never logged or audited.</param>
/// <param name="IsCurrent">Whether it is the session this application uses to look.</param>
public sealed record SessionInfoDto(
    string Id,
    string? User,
    string? Database,
    string? Host,
    string? State,
    long? DurationSeconds,
    string? WaitEvent,
    string? QueryText,
    bool IsCurrent);

/// <summary>A wait caused by another session.</summary>
/// <param name="BlockedId">Session that waits.</param>
/// <param name="BlockingId">Session that holds what it waits for.</param>
/// <param name="WaitSeconds">How long it waits, if known.</param>
/// <param name="LockMode">Lock mode or wait type.</param>
/// <param name="ObjectName">What is locked, if known.</param>
/// <param name="BlockedQuery">Statement of the waiting session (never logged).</param>
public sealed record LockInfoDto(string BlockedId, string BlockingId, long? WaitSeconds, string? LockMode, string? ObjectName, string? BlockedQuery)
{
    /// <summary>Whether <see cref="WaitSeconds"/> counts the statement, not the wait itself.</summary>
    public bool WaitEstimated { get; init; }

    /// <summary>User of the waiting session, if known.</summary>
    public string? BlockedUser { get; init; }

    /// <summary>User of the blocking session, if known.</summary>
    public string? BlockerUser { get; init; }

    /// <summary>State of the blocking session, as the server names it.</summary>
    public string? BlockerState { get; init; }

    /// <summary>Whether the blocking session holds an open transaction.</summary>
    public bool BlockerOpenTransaction { get; init; }

    /// <summary>Current or last statement of the blocking session (never logged).</summary>
    public string? BlockerQuery { get; init; }
}

/// <summary>The sessions at a moment.</summary>
/// <param name="Sessions">The sessions, longest first.</param>
/// <param name="Origin">Where the data comes from (<c>server</c>).</param>
/// <param name="Granularity">See <see cref="MonitorGranularity"/>.</param>
/// <param name="CollectedAtUtc">When it was read.</param>
public sealed record SessionsSnapshotDto(IReadOnlyList<SessionInfoDto> Sessions, string Origin, string Granularity, DateTimeOffset CollectedAtUtc);

/// <summary>The waits at a moment.</summary>
/// <param name="Locks">The waits, longest first.</param>
/// <param name="Origin">Where the data comes from.</param>
/// <param name="Granularity">See <see cref="MonitorGranularity"/>.</param>
/// <param name="CollectedAtUtc">When it was read.</param>
public sealed record LocksSnapshotDto(IReadOnlyList<LockInfoDto> Locks, string Origin, string Granularity, DateTimeOffset CollectedAtUtc)
{
    /// <summary>Why the waits may be incomplete: <c>permission</c>, <c>performance_schema</c>, <c>extra_failed</c> or <c>truncated</c>.</summary>
    public IReadOnlyList<string> Notices { get; init; } = [];
}

/// <summary>Asks to end a session of the server; the first call returns the confirmation to show (RF-MDA-050).</summary>
/// <param name="SessionId">The application session used to reach the server.</param>
/// <param name="TargetSessionId">The server's id of the session to end.</param>
/// <param name="ConfirmationToken">Token of the confirmation, on the second call.</param>
public sealed record KillSessionRequest(Guid SessionId, string TargetSessionId, string? ConfirmationToken);

/// <summary>The answer to <see cref="KillSessionRequest"/>.</summary>
/// <param name="Done">Whether the server accepted the command.</param>
/// <param name="ErrorCode">Code of the failure, if any.</param>
/// <param name="Message">Message of the failure, if any.</param>
/// <param name="Confirmation">What the user has to confirm, when nothing ran yet.</param>
public sealed record KillSessionResultDto(bool Done, string? ErrorCode, string? Message, MyDataAdministrator.Application.Contracts.Queries.ConfirmationRequestDto? Confirmation);
