using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Domain.Queries;

/// <summary>How much of each executed command the local history keeps (ADR-MDA-006).</summary>
public enum QueryHistoryMode
{
    /// <summary>Keeps the full text, except for commands that manage credentials.</summary>
    Full,

    /// <summary>Keeps only the hash and metadata, never the text.</summary>
    MetadataOnly,

    /// <summary>Keeps nothing.</summary>
    Off,
}

/// <summary>How an execution ended.</summary>
public enum QueryOutcome
{
    /// <summary>The command ran to completion.</summary>
    Succeeded,

    /// <summary>The server rejected the command, or it timed out.</summary>
    Failed,

    /// <summary>The user cancelled the command.</summary>
    Cancelled,

    /// <summary>The application blocked the command before sending it (read-only profile).</summary>
    Blocked,
}

/// <summary>Retention and mode of the SQL history (ADR-MDA-006).</summary>
/// <param name="Mode">What is kept.</param>
/// <param name="RetentionDays">Entries older than this many days are removed.</param>
/// <param name="MaxEntries">Only the newest entries up to this count are kept.</param>
public sealed record QueryHistorySettings(QueryHistoryMode Mode, int RetentionDays, int MaxEntries)
{
    /// <summary>ADR-MDA-006 defaults: full text, 90 days, 10,000 entries.</summary>
    public static QueryHistorySettings Default { get; } = new(QueryHistoryMode.Full, 90, 10_000);

    /// <summary>Largest retention accepted.</summary>
    public const int MaxRetentionDays = 3650;

    /// <summary>Smallest entry limit accepted.</summary>
    public const int MinEntries = 100;

    /// <summary>Largest entry limit accepted.</summary>
    public const int MaxEntriesLimit = 1_000_000;

    /// <summary>Whether the values are inside the accepted ranges.</summary>
    public bool IsValid =>
        Enum.IsDefined(Mode)
        && RetentionDays is >= 1 and <= MaxRetentionDays
        && MaxEntries is >= MinEntries and <= MaxEntriesLimit;
}

/// <summary>One executed command in the local history. Never holds parameters or result rows.</summary>
/// <param name="Id">Entry identifier.</param>
/// <param name="ConnectionId">Connection it ran on; null once that connection is deleted.</param>
/// <param name="ConnectorId">Connector of the connection, kept so the entry stays readable.</param>
/// <param name="SqlText">The command text, or null when the mode, the size or the content forbids keeping it.</param>
/// <param name="SqlHash">SHA-256 (hex) of the complete command text.</param>
/// <param name="TextTruncated">Whether <paramref name="SqlText"/> was cut at the size limit.</param>
/// <param name="StatementCount">Number of statements in the command.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="DurationMilliseconds">Time taken.</param>
/// <param name="RowsAffected">Rows affected, if reported.</param>
/// <param name="ErrorCode">Error code, on failure.</param>
/// <param name="ExecutedAtUtc">When it ran.</param>
public sealed record QueryHistoryEntry(
    Guid Id,
    ConnectionId? ConnectionId,
    string ConnectorId,
    string? SqlText,
    string SqlHash,
    bool TextTruncated,
    int StatementCount,
    QueryOutcome Outcome,
    long DurationMilliseconds,
    long? RowsAffected,
    string? ErrorCode,
    DateTimeOffset ExecutedAtUtc);
