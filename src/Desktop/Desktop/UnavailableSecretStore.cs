using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Desktop;

/// <summary>Secret store for systems without a supported OS store: every operation fails with a dependency error.</summary>
internal sealed class UnavailableSecretStore : ISecretStore
{
    private static readonly Error Unavailable = SecretStoreErrors.Unavailable("No supported secret store on this operating system.");

    public Task<Result<SecretReference>> StoreAsync(ReadOnlyMemory<char> secret, CancellationToken cancellationToken) =>
        Task.FromResult<Result<SecretReference>>(Unavailable);

    public Task<Result<SecretLease>> AcquireAsync(SecretReference reference, CancellationToken cancellationToken) =>
        Task.FromResult<Result<SecretLease>>(Unavailable);

    public Task<Result<Unit>> DeleteAsync(SecretReference reference, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure(Unavailable));
}
