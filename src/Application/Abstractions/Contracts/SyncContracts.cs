namespace MyDataAdministrator.Application.Contracts.Schema;

/// <summary>What a synchronization of a database with a desired structure asks for (RF-MDA-043, ADR-MDA-026).</summary>
/// <param name="SessionId">The open session of the database to change; its structure is read again when the request runs.</param>
/// <param name="Desired">The structure to reach.</param>
/// <param name="ConfirmationToken">Token of the preview, tied to the hash of the script.</param>
/// <param name="KeepExtraTables">Whether tables that only the database has stay, instead of being dropped.</param>
public sealed record SyncRequest(Guid SessionId, SchemaSnapshot Desired, string? ConfirmationToken = null, bool KeepExtraTables = false);

/// <summary>The preview of a synchronization: what differs, the exact script and the confirmation to run it.</summary>
/// <param name="Plan">Differences and script.</param>
/// <param name="Destructive">Whether any step removes something.</param>
/// <param name="Production">Whether the connection is a production one.</param>
/// <param name="Transactional">Whether the steps run in one transaction (the dialect has transactional DDL).</param>
/// <param name="Blocked">Why it cannot run (read-only connection, a step the dialect cannot do); null when it can.</param>
/// <param name="Confirmation">The confirmation to send back with the run; null when blocked or there is nothing to do.</param>
public sealed record SyncPreviewDto(SchemaPlan Plan, bool Destructive, bool Production, bool Transactional, string? Blocked, Contracts.Queries.ConfirmationRequestDto? Confirmation);

/// <summary>How a synchronization ended.</summary>
public enum SyncStatus
{
    /// <summary>The structures were already equivalent; nothing ran.</summary>
    NothingToDo,

    /// <summary>Every step ran.</summary>
    Applied,

    /// <summary>A step failed and the transaction undid everything.</summary>
    RolledBack,

    /// <summary>A step failed in a dialect without transactional DDL; the steps before it stay.</summary>
    PartiallyApplied,

    /// <summary>The first step failed; nothing changed.</summary>
    Failed,

    /// <summary>The server needs the user to confirm first.</summary>
    ConfirmationRequired,
}

/// <summary>The result of running a synchronization.</summary>
/// <param name="Status">How it ended.</param>
/// <param name="StepsTotal">Statements of the script.</param>
/// <param name="StepsApplied">Statements that stay applied.</param>
/// <param name="ErrorCode">Error code of the failed step.</param>
/// <param name="Message">Message of the failed step.</param>
/// <param name="FailedStep">1-based number of the failed step.</param>
/// <param name="Confirmation">The confirmation to send back when <see cref="Status"/> is <see cref="SyncStatus.ConfirmationRequired"/>.</param>
public sealed record SyncResultDto(
    SyncStatus Status, int StepsTotal, int StepsApplied, string? ErrorCode, string? Message, int? FailedStep, Contracts.Queries.ConfirmationRequestDto? Confirmation);

/// <summary>A run of the history as shown to the user; it never has the script.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="ConnectionId">Connection; null once deleted.</param>
/// <param name="StartedAtUtc">When it started.</param>
/// <param name="Status">How it ended.</param>
/// <param name="StepsTotal">Statements of the script.</param>
/// <param name="StepsApplied">Statements that stay applied.</param>
/// <param name="Destructive">Whether any step removes something.</param>
/// <param name="ErrorCode">Error code of the failed step.</param>
public sealed record MigrationRunDto(
    Guid Id, Guid? ConnectionId, DateTimeOffset StartedAtUtc, Domain.Migration.MigrationStatus Status, int StepsTotal, int StepsApplied, bool Destructive, string? ErrorCode);
