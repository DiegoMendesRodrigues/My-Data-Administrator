namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>
/// Row of <c>connection_profiles</c> (DADS §14.3). Holds only a reference to the secret, never
/// the secret itself.
/// </summary>
internal sealed class ConnectionProfileRecord
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public required string ConnectorId { get; set; }

    public required string Environment { get; set; }

    public required string AuthenticationKind { get; set; }

    public required string Endpoint { get; set; }

    public string? DatabaseOrCatalog { get; set; }

    public string? UserName { get; set; }

    public string? SecretProvider { get; set; }

    public string? SecretKey { get; set; }

    public bool IsReadOnly { get; set; }

    public bool RequireTls { get; set; }

    public int ConnectTimeoutSeconds { get; set; }

    public string? GroupName { get; set; }

    public string? ProviderOptions { get; set; }

    public string? NetworkRoute { get; set; }

    public required string CreatedAtUtc { get; set; }

    public required string UpdatedAtUtc { get; set; }
}
