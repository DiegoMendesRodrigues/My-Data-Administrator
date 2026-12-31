using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Connections;

/// <summary>Removes from the secret store what no profile refers to any more.</summary>
internal static class SecretCleanup
{
    /// <summary>Deletes each secret, even if the caller cancelled; a failure is only reported, for the log.</summary>
    /// <param name="secrets">Store.</param>
    /// <param name="references">Secrets to delete.</param>
    /// <param name="onFailure">Receives the error code of a secret that stayed behind.</param>
    public static async Task DeleteUnusedAsync(this ISecretStore secrets, IEnumerable<SecretReference> references, Action<string> onFailure)
    {
        foreach (var secret in references)
        {
            var deleted = await secrets.DeleteAsync(secret, CancellationToken.None).ConfigureAwait(false);
            if (deleted.IsFailure)
            {
                onFailure(deleted.Error.Code);
            }
        }
    }
}
