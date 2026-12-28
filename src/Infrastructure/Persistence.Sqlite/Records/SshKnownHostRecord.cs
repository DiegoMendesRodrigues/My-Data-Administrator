namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>ssh_known_hosts</c>.</summary>
internal sealed class SshKnownHostRecord
{
    public required string Host { get; set; }

    public int Port { get; set; }

    public required string Algorithm { get; set; }

    public required string Sha256 { get; set; }

    public required string AddedAtUtc { get; set; }
}
