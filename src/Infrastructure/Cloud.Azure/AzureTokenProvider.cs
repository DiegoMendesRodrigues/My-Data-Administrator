using Azure.Core;
using Azure.Identity;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Infrastructure.Cloud.Azure;

/// <summary>
/// Issues Microsoft Entra ID tokens for Azure SQL (ADR-MDA-031). Credentials come only from <c>DefaultAzureCredential</c> (environment,
/// Azure CLI, Visual Studio, interactive browser); the token cache stays in memory and nothing is stored.
/// </summary>
internal sealed class AzureTokenProvider : IAccessTokenProvider
{
    /// <summary>Option with the Entra tenant to sign in to.</summary>
    public const string TenantOption = "tenant";

    internal const string Scope = "https://database.windows.net/.default";

    public string Kind => AccessTokenKinds.AzureEntra;

    public async Task<Result<SecretLease>> AcquireAsync(AccessTokenRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            var options = new DefaultAzureCredentialOptions { ExcludeInteractiveBrowserCredential = false };
            if (request.Options.TryGetValue(TenantOption, out var tenant) && !string.IsNullOrWhiteSpace(tenant))
            {
                options.TenantId = tenant.Trim();
            }

            var token = await new DefaultAzureCredential(options)
                .GetTokenAsync(new TokenRequestContext([Scope]), cancellationToken)
                .ConfigureAwait(false);
            return new SecretLease(token.Token.ToCharArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }
        catch (Exception ex) when (ex is CredentialUnavailableException or AuthenticationFailedException)
        {
            return new Error(
                "azure.credentials_missing",
                "No Microsoft Entra credential was found. Sign in with the Azure CLI (az login) or set the 'tenant' option.",
                ErrorCategory.Dependency);
        }
    }
}
