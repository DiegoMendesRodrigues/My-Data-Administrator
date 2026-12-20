namespace MyDataAdministrator.Application.Contracts.History;

/// <summary>An entry of the SQL history, as shown to the user.</summary>
/// <param name="Id">Entry identifier.</param>
/// <param name="ConnectionId">Connection it ran on; null once that connection is deleted.</param>
/// <param name="ConnectorId">Connector of the connection.</param>
/// <param name="SqlText">The command text; null when it was not kept.</param>
/// <param name="TextTruncated">Whether the text was cut at the size limit.</param>
/// <param name="StatementCount">Number of statements.</param>
/// <param name="Outcome">How it ended: succeeded, failed, cancelled or blocked.</param>
/// <param name="DurationMilliseconds">Time taken.</param>
/// <param name="RowsAffected">Rows affected, if reported.</param>
/// <param name="ErrorCode">Error code, on failure.</param>
/// <param name="ExecutedAtUtc">When it ran.</param>
public sealed record QueryHistoryEntryDto(
    Guid Id,
    Guid? ConnectionId,
    string ConnectorId,
    string? SqlText,
    bool TextTruncated,
    int StatementCount,
    string Outcome,
    long DurationMilliseconds,
    long? RowsAffected,
    string? ErrorCode,
    DateTimeOffset ExecutedAtUtc);

/// <summary>Mode and retention of the history.</summary>
/// <param name="Mode">Full, MetadataOnly or Off.</param>
/// <param name="RetentionDays">Days an entry is kept.</param>
/// <param name="MaxEntries">Most entries kept.</param>
public sealed record QueryHistorySettingsDto(string Mode, int RetentionDays, int MaxEntries);
