namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>ai_providers</c>. The key is only a reference to the secret store.</summary>
internal sealed class AiProviderRecord
{
    public string Id { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Endpoint { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public bool IsRemote { get; set; }

    public string? SecretProvider { get; set; }

    public string? SecretKey { get; set; }

    public string CreatedAtUtc { get; set; } = string.Empty;

    public string UpdatedAtUtc { get; set; } = string.Empty;
}
