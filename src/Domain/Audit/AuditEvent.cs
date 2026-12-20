using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Domain.Audit;

/// <summary>How an audited operation ended.</summary>
public enum AuditOutcome
{
    /// <summary>It ran to completion.</summary>
    Succeeded,

    /// <summary>The server rejected it, or it timed out.</summary>
    Failed,

    /// <summary>The user cancelled it.</summary>
    Cancelled,

    /// <summary>The application refused to run it.</summary>
    Blocked,
}

/// <summary>Retention and switch of the local audit trail (ADR-MDA-016).</summary>
/// <param name="Enabled">Whether events are recorded.</param>
/// <param name="RetentionDays">Events older than this are removed.</param>
/// <param name="MaxEntries">Only this many of the newest events are kept.</param>
public sealed record AuditSettings(bool Enabled, int RetentionDays, int MaxEntries)
{
    /// <summary>Largest retention accepted.</summary>
    public const int MaxRetentionDays = 3650;

    /// <summary>Largest number of events accepted.</summary>
    public const int MaxEntriesLimit = 1_000_000;

    /// <summary>On, 7 days, 50,000 events (ADR-MDA-016).</summary>
    public static AuditSettings Default { get; } = new(true, 7, 50_000);

    /// <summary>Whether the values are inside the accepted ranges.</summary>
    public bool IsValid => RetentionDays is >= 1 and <= MaxRetentionDays && MaxEntries is >= 100 and <= MaxEntriesLimit;
}

/// <summary>
/// One audited operation. It never holds SQL text, parameters, values or results (ADR-MDA-016): the
/// details are limited to facts such as the connector, the environment, the risk and a hash of the text.
/// </summary>
/// <param name="Id">Event identifier.</param>
/// <param name="ConnectionId">Connection it ran on; null once that connection is deleted.</param>
/// <param name="Operation">What was done, for example <c>query.execute</c>.</param>
/// <param name="Target">The object it named, when the text showed one.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="OccurredAtUtc">When it happened.</param>
/// <param name="CorrelationId">Identifier shared with the operation's logs and history.</param>
/// <param name="DetailsJson">Small JSON object with the facts above; never SQL or values.</param>
public sealed record AuditEvent(
    Guid Id,
    ConnectionId? ConnectionId,
    string Operation,
    string? Target,
    AuditOutcome Outcome,
    DateTimeOffset OccurredAtUtc,
    Guid CorrelationId,
    string? DetailsJson);
