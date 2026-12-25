namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

internal sealed class SavedTaskRecord
{
    public string Id { get; set; } = string.Empty;

    public string ConnectionId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;
}
