namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>git_host_accounts</c>. The token is only a reference to the secret store.</summary>
internal sealed class GitHostAccountRecord
{
    public string Id { get; set; } = string.Empty;

    public string Login { get; set; } = string.Empty;

    public string SecretProvider { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public string CreatedAtUtc { get; set; } = string.Empty;
}
