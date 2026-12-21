using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Domain.Migration;

/// <summary>How a schema synchronization ended (RF-MDA-043, ADR-MDA-026).</summary>
public enum MigrationStatus
{
    /// <summary>Every step ran.</summary>
    Applied,

    /// <summary>A step failed and the dialect has no transactional DDL: the steps before it stay.</summary>
    PartiallyApplied,

    /// <summary>A step failed and everything was undone by the transaction.</summary>
    RolledBack,

    /// <summary>The first step failed; nothing changed.</summary>
    Failed,

    /// <summary>The user cancelled it.</summary>
    Cancelled,
}

/// <summary>
/// One run of a schema synchronization, kept in the local history. It never holds the script, only its hash and counts
/// (ADR-MDA-026, like the audit trail).
/// </summary>
/// <param name="Id">Identifier.</param>
/// <param name="ConnectionId">Connection it ran on; null once that connection is deleted.</param>
/// <param name="StartedAtUtc">When it started.</param>
/// <param name="Status">How it ended.</param>
/// <param name="StepsTotal">Number of statements of the script.</param>
/// <param name="StepsApplied">Statements that stay applied.</param>
/// <param name="Destructive">Whether any step removes something.</param>
/// <param name="ScriptHash">SHA-256 of the script.</param>
/// <param name="ErrorCode">Error code, when a step failed.</param>
public sealed record MigrationRun(
    Guid Id,
    ConnectionId? ConnectionId,
    DateTimeOffset StartedAtUtc,
    MigrationStatus Status,
    int StepsTotal,
    int StepsApplied,
    bool Destructive,
    string ScriptHash,
    string? ErrorCode);
