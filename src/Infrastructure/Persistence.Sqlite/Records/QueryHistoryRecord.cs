namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>
/// Row of <c>query_history</c> (DADS §14.3, with the ADR-MDA-006 changes: nullable text, hash,
/// truncation flag, connector and statement count). Never holds parameters or result rows.
/// </summary>
internal sealed class QueryHistoryRecord
{
    public required string Id { get; set; }

    public string? ConnectionId { get; set; }

    public required string ConnectorId { get; set; }

    public string? SqlText { get; set; }

    public required string SqlHash { get; set; }

    public bool TextTruncated { get; set; }

    public int StatementCount { get; set; }

    public required string Outcome { get; set; }

    public long DurationMilliseconds { get; set; }

    public long? RowsAffected { get; set; }

    public string? ErrorCode { get; set; }

    public required string ExecutedAtUtc { get; set; }
}
