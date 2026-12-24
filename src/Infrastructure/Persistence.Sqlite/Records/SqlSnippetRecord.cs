namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

internal sealed class SqlSnippetRecord
{
    public string Id { get; set; } = string.Empty;

    public string Abbreviation { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public string? Dialect { get; set; }

    public bool Enabled { get; set; }
}
