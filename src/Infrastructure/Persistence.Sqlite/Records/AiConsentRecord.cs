namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>ai_consents</c>.</summary>
internal sealed class AiConsentRecord
{
    public string ProviderId { get; set; } = string.Empty;

    public string EndpointHash { get; set; } = string.Empty;

    public string GrantedAtUtc { get; set; } = string.Empty;
}
