using Amazon;
using Amazon.DSQL.Util;
using Amazon.RDS.Util;
using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;
using Amazon.Runtime.Credentials;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Infrastructure.Cloud.Aws;

/// <summary>
/// Issues AWS IAM database tokens for RDS, Aurora and Aurora DSQL (ADR-MDA-031). Credentials come only from the SDK chain (an
/// optional named profile from the options, SSO, environment, instance role); the application stores no AWS key.
/// </summary>
internal sealed class AwsTokenProvider : IAccessTokenProvider
{
    /// <summary>Option with the region; when absent it is read from the host name, then from the SDK configuration.</summary>
    public const string RegionOption = "region";

    /// <summary>Option with the name of the AWS profile to use instead of the default chain.</summary>
    public const string ProfileOption = "aws_profile";

    public string Kind => AccessTokenKinds.AwsIam;

    public async Task<Result<SecretLease>> AcquireAsync(AccessTokenRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            var region = ResolveRegion(request);
            if (region is null)
            {
                return Error.Validation("aws.region_required", "Set the 'region' option: it could not be read from the host name or the AWS configuration.");
            }

            var credentials = ResolveCredentials(request.Options);
            if (credentials is null)
            {
                return NoCredentials();
            }

            cancellationToken.ThrowIfCancellationRequested();
            var token = request.Service == "dsql"
                ? string.Equals(request.UserName, "admin", StringComparison.Ordinal)
                    ? await DSQLAuthTokenGenerator.GenerateDbConnectAdminAuthTokenAsync(credentials, region, request.Host).ConfigureAwait(false)
                    : await DSQLAuthTokenGenerator.GenerateDbConnectAuthTokenAsync(credentials, region, request.Host).ConfigureAwait(false)
                : string.IsNullOrWhiteSpace(request.UserName)
                    ? null
                    : await RDSAuthTokenGenerator.GenerateAuthTokenAsync(credentials, region, request.Host, request.Port, request.UserName).ConfigureAwait(false);
            return token is null
                ? Error.Validation("aws.user_required", "AWS IAM authentication needs the database user name.")
                : new SecretLease(token.ToCharArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }
        catch (AmazonClientException)
        {
            // The message of the SDK can name files and profiles; the user gets the fixed, actionable one.
            return NoCredentials();
        }
    }

    internal static RegionEndpoint? ResolveRegion(AccessTokenRequest request)
    {
        if (request.Options.TryGetValue(RegionOption, out var name) && !string.IsNullOrWhiteSpace(name))
        {
            return RegionEndpoint.GetBySystemName(name.Trim());
        }

        if (RegionFromHost(request.Host) is { } fromHost)
        {
            return RegionEndpoint.GetBySystemName(fromHost);
        }

        try
        {
            return FallbackRegionFactory.GetRegionEndpoint();
        }
        catch (AmazonClientException)
        {
            return null;
        }
    }

    /// <summary>Reads the region of <c>x.y.sa-east-1.rds.amazonaws.com</c> and <c>x.dsql.us-east-1.on.aws</c>.</summary>
    internal static string? RegionFromHost(string host)
    {
        var parts = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 1; i < parts.Length; i++)
        {
            if (parts[i] == "rds" && IsRegion(parts[i - 1]))
            {
                return parts[i - 1];
            }

            if (parts[i] == "dsql" && i + 1 < parts.Length && IsRegion(parts[i + 1]))
            {
                return parts[i + 1];
            }
        }

        return null;
    }

    private static bool IsRegion(string text) =>
        text.Length >= 9 && text.Count(c => c == '-') >= 2 && char.IsDigit(text[^1]) && text.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');

    private static AWSCredentials? ResolveCredentials(IReadOnlyDictionary<string, string> options)
    {
        if (options.TryGetValue(ProfileOption, out var profile) && !string.IsNullOrWhiteSpace(profile))
        {
            return new CredentialProfileStoreChain().TryGetAWSCredentials(profile.Trim(), out var named) ? named : null;
        }

        return DefaultAWSCredentialsIdentityResolver.GetCredentials();
    }

    private static Error NoCredentials() =>
        new("aws.credentials_missing",
            "No AWS credential was found. Sign in with the AWS CLI (aws configure, aws sso login) or set the 'aws_profile' option.",
            ErrorCategory.Dependency);
}
