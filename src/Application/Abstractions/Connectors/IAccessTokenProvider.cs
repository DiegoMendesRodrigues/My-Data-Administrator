using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Names of the identity providers that issue access tokens for a database (ADR-MDA-031).</summary>
public static class AccessTokenKinds
{
    /// <summary>AWS IAM database authentication (RDS, Aurora and Aurora DSQL).</summary>
    public const string AwsIam = "aws-iam";

    /// <summary>Microsoft Entra ID (Azure SQL).</summary>
    public const string AzureEntra = "azure-entra";

    /// <summary>Google Cloud IAM database authentication (Cloud SQL, AlloyDB).</summary>
    public const string GoogleIam = "google-iam";
}

/// <summary>What an identity provider needs to issue a database token. Holds no secret.</summary>
/// <param name="Kind">Identity provider (<see cref="AccessTokenKinds"/>).</param>
/// <param name="Service">Cloud service the token is for (<c>rds</c>, <c>dsql</c>, <c>sql</c>, <c>cloudsql</c>).</param>
/// <param name="Host">Host of the database server.</param>
/// <param name="Port">Port of the database server.</param>
/// <param name="UserName">Database user the token is for, if any.</param>
/// <param name="Options">Non-sensitive options of the profile (region, profile name, tenant).</param>
public sealed record AccessTokenRequest(
    string Kind,
    string Service,
    string Host,
    int Port,
    string? UserName,
    IReadOnlyDictionary<string, string> Options);

/// <summary>
/// Issues short-lived database tokens from the credentials the cloud SDK already finds on the machine (profile, SSO, CLI, ADC).
/// The application never stores cloud keys, and the token lives only in a <see cref="SecretLease"/> (ADR-MDA-031).
/// </summary>
public interface IAccessTokenProvider
{
    /// <summary>Identity provider this adapter serves (<see cref="AccessTokenKinds"/>).</summary>
    string Kind { get; }

    /// <summary>Issues a token. A machine with no credential for the provider gets a clear <c>Dependency</c> error.</summary>
    Task<Result<SecretLease>> AcquireAsync(AccessTokenRequest request, CancellationToken cancellationToken);
}

/// <summary>Gives the credential a profile connects with: its stored password, or a token from the cloud identity.</summary>
public interface ICredentialSource
{
    /// <summary>
    /// Returns the lease to put in <see cref="ConnectionOptions.Secret"/>, or <c>null</c> when the profile has no credential.
    /// The caller disposes the lease.
    /// </summary>
    Task<Result<SecretLease?>> AcquireAsync(ConnectionProfile profile, CancellationToken cancellationToken);
}
