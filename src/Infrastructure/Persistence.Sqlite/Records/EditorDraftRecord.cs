namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>editor_drafts</c> (RF-MDA-025): an editor tab kept for the next time the connection opens.</summary>
internal sealed class EditorDraftRecord
{
    public required string Id { get; set; }

    public required string ConnectionId { get; set; }

    /// <summary>Database opened besides the connection's own (ADR-MDA-072); empty for the connection's own.</summary>
    public string DatabaseName { get; set; } = string.Empty;

    public required string ConnectorId { get; set; }

    public required string Title { get; set; }

    public string? FilePath { get; set; }

    public string? SqlText { get; set; }

    public int CaretOffset { get; set; }

    public int SortOrder { get; set; }

    public required string UpdatedAtUtc { get; set; }
}
