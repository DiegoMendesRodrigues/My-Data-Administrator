using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Infrastructure.Security.Windows;

/// <summary>
/// <see cref="ISecretStore"/> over the Windows Credential Manager: generic credentials of the
/// current user, persisted on this machine only (ADR-MDA-003).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class WindowsCredentialStore : ISecretStore
{
    /// <summary>Provider name stored in <see cref="SecretReference.Provider"/>.</summary>
    public const string ProviderName = "windows-credential-manager";

    /// <summary>Longest secret accepted, in characters (the API limit is 2560 bytes of UTF-16).</summary>
    public const int MaxSecretLength = NativeMethods.MaxBlobBytes / sizeof(char);

    private const string TargetPrefix = "MyDataAdministrator/";

    /// <inheritdoc />
    public Task<Result<SecretReference>> StoreAsync(ReadOnlyMemory<char> secret, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result<SecretReference>.Cancelled());
        }

        if (secret.IsEmpty)
        {
            return Task.FromResult<Result<SecretReference>>(SecretStoreErrors.Empty);
        }

        if (secret.Length > MaxSecretLength)
        {
            return Task.FromResult<Result<SecretReference>>(SecretStoreErrors.TooLong(MaxSecretLength));
        }

        var reference = new SecretReference(ProviderName, SecretKeys.New());
        return Task.FromResult(Write(reference, secret.Span));
    }

    /// <inheritdoc />
    public Task<Result<SecretLease>> AcquireAsync(SecretReference reference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result<SecretLease>.Cancelled());
        }

        return Task.FromResult(IsOwn(reference) ? Read(reference) : SecretStoreErrors.InvalidReference);
    }

    /// <inheritdoc />
    public Task<Result<Unit>> DeleteAsync(SecretReference reference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result<Unit>.Cancelled());
        }

        return Task.FromResult(IsOwn(reference) ? Delete(reference) : Result.Failure(SecretStoreErrors.InvalidReference));
    }

    private static bool IsOwn(SecretReference reference) =>
        reference.Provider == ProviderName && SecretKeys.IsValid(reference.Key);

    private static string Target(SecretReference reference) => TargetPrefix + reference.Key;

    private static Result<SecretReference> Write(SecretReference reference, ReadOnlySpan<char> secret)
    {
        fixed (char* target = Target(reference))
        fixed (char* blob = secret)
        {
            var credential = new NativeMethods.Credential
            {
                Type = NativeMethods.CredTypeGeneric,
                TargetName = target,
                CredentialBlobSize = (uint)(secret.Length * sizeof(char)),
                CredentialBlob = (byte*)blob,
                Persist = NativeMethods.CredPersistLocalMachine,
            };

            return NativeMethods.CredWrite(&credential, 0) ? reference : Failure(Marshal.GetLastPInvokeError());
        }
    }

    private static Result<SecretLease> Read(SecretReference reference)
    {
        NativeMethods.Credential* credential = null;
        fixed (char* target = Target(reference))
        {
            if (!NativeMethods.CredRead(target, NativeMethods.CredTypeGeneric, 0, &credential))
            {
                return Failure(Marshal.GetLastPInvokeError());
            }
        }

        try
        {
            var bytes = (int)credential->CredentialBlobSize;
            var buffer = new char[bytes / sizeof(char)];
            new ReadOnlySpan<char>(credential->CredentialBlob, buffer.Length).CopyTo(buffer);
            new Span<byte>(credential->CredentialBlob, bytes).Clear();
            return new SecretLease(buffer);
        }
        finally
        {
            NativeMethods.CredFree(credential);
        }
    }

    private static Result<Unit> Delete(SecretReference reference)
    {
        fixed (char* target = Target(reference))
        {
            if (NativeMethods.CredDelete(target, NativeMethods.CredTypeGeneric, 0))
            {
                return Result.Success();
            }
        }

        var error = Marshal.GetLastPInvokeError();
        return error == NativeMethods.ErrorNotFound ? Result.Success() : Result.Failure(Failure(error));
    }

    private static Error Failure(int win32Error) => win32Error switch
    {
        NativeMethods.ErrorNotFound => SecretStoreErrors.NotFound,
        NativeMethods.ErrorNoSuchLogonSession => SecretStoreErrors.Unavailable("This logon session has no credential store."),
        _ => SecretStoreErrors.OperationFailed($"Win32 error {win32Error}."),
    };
}
