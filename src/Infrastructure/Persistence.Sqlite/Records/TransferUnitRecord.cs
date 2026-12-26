namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

internal sealed class TransferUnitRecord
{
    public required string Id { get; set; }

    public required string ConnectionId { get; set; }

    public string? DatabaseName { get; set; }

    public required string Tables { get; set; }

    public required string CreatedAtUtc { get; set; }
}
