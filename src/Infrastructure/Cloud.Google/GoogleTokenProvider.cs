using global::Google;
using global::Google.Apis.Auth.OAuth2;
using global::Google.Apis.Auth.OAuth2.Responses;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Infrastructure.Cloud.Google;

/// <summary>
/// Issues Google Cloud IAM database tokens for Cloud SQL and AlloyDB (ADR-MDA-031). Credentials come only from the Application Default
/// Credentials (<c>gcloud auth application-default login</c>, environment, service account); nothing is stored.
/// </summary>
internal sealed class GoogleTokenProvider : IAccessTokenProvider
{
    internal const string Scope = "https://www.googleapis.com/auth/sqlservice.login";

    public string Kind => AccessTokenKinds.GoogleIam;

    public async Task<Result<SecretLease>> AcquireAsync(AccessTokenRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            var credential = (await GoogleCredential.GetApplicationDefaultAsync(cancellationToken).ConfigureAwait(false)).CreateScoped(Scope);
            var token = await ((ITokenAccess)credential).GetAccessTokenForRequestAsync(null, cancellationToken).ConfigureAwait(false);
            return string.IsNullOrEmpty(token) ? NoCredentials() : new SecretLease(token.ToCharArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }
        catch (Exception ex) when (ex is InvalidOperationException or TokenResponseException or GoogleApiException)
        {
            return NoCredentials();
        }
    }

    private static Error NoCredentials() =>
        new("google.credentials_missing",
            "No Google Cloud credential was found. Sign in with 'gcloud auth application-default login'.",
            ErrorCategory.Dependency);
}
