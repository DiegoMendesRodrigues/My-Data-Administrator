using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Security;

/// <summary>
/// Port to the operating-system secret store (Windows Credential Manager, Linux Secret Service).
/// Secrets are never written to SQLite, configuration files or logs (DADS §16.1).
/// </summary>
public interface ISecretStore
{
    /// <summary>Stores a secret and returns an opaque reference to it.</summary>
    /// <param name="secret">Secret characters; the caller clears its own buffer afterwards.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Result<SecretReference>> StoreAsync(ReadOnlyMemory<char> secret, CancellationToken cancellationToken);

    /// <summary>Reads a secret into a short-lived lease that must be disposed after use.</summary>
    Task<Result<SecretLease>> AcquireAsync(SecretReference reference, CancellationToken cancellationToken);

    /// <summary>Deletes a secret. Deleting a missing secret succeeds.</summary>
    Task<Result<Unit>> DeleteAsync(SecretReference reference, CancellationToken cancellationToken);
}
