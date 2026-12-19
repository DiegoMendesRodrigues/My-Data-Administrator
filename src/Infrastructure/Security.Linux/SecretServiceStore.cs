using System.Runtime.Versioning;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Infrastructure.Security.Linux;

/// <summary>
/// <see cref="ISecretStore"/> over the freedesktop Secret Service (GNOME Keyring, KWallet,
/// KeePassXC) through <c>secret-tool</c> from libsecret-tools (ADR-MDA-003).
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class SecretServiceStore : ISecretStore
{
    /// <summary>Provider name stored in <see cref="SecretReference.Provider"/>.</summary>
    public const string ProviderName = "secret-service";

    /// <summary>Longest secret accepted, in characters.</summary>
    public const int MaxSecretLength = 16 * 1024;

    private const string ApplicationAttribute = "application";
    private const string ApplicationValue = "my-data-administrator";
    private const string KeyAttribute = "key";

    private readonly ISecretToolRunner _runner;

    /// <summary>Creates the store over the system <c>secret-tool</c>.</summary>
    public SecretServiceStore()
        : this(new SecretToolRunner())
    {
    }

    internal SecretServiceStore(ISecretToolRunner runner) => _runner = runner;

    /// <inheritdoc />
    public async Task<Result<SecretReference>> StoreAsync(ReadOnlyMemory<char> secret, CancellationToken cancellationToken)
    {
        if (secret.IsEmpty)
        {
            return SecretStoreErrors.Empty;
        }

        if (secret.Length > MaxSecretLength)
        {
            return SecretStoreErrors.TooLong(MaxSecretLength);
        }

        var reference = new SecretReference(ProviderName, SecretKeys.New());
        string[] arguments = ["store", "--label=My Data Administrator", .. Attributes(reference)];
        var outcome = await RunAsync(arguments, secret, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        return outcome.Value.ExitCode == 0 ? reference : Failure(outcome.Value);
    }

    /// <inheritdoc />
    public async Task<Result<SecretLease>> AcquireAsync(SecretReference reference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (!IsOwn(reference))
        {
            return SecretStoreErrors.InvalidReference;
        }

        string[] arguments = ["lookup", .. Attributes(reference)];
        var outcome = await RunAsync(arguments, ReadOnlyMemory<char>.Empty, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        var result = outcome.Value;
        if (result.ExitCode == 0 && result.StandardOutput.Length > 0)
        {
            return new SecretLease(result.StandardOutput.ToCharArray());
        }

        // secret-tool lookup exits with 1 and prints nothing when the item does not exist.
        return result.ExitCode is 0 or 1 && string.IsNullOrWhiteSpace(result.StandardError)
            ? SecretStoreErrors.NotFound
            : Failure(result);
    }

    /// <inheritdoc />
    public async Task<Result<Unit>> DeleteAsync(SecretReference reference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (!IsOwn(reference))
        {
            return SecretStoreErrors.InvalidReference;
        }

        string[] arguments = ["clear", .. Attributes(reference)];
        var outcome = await RunAsync(arguments, ReadOnlyMemory<char>.Empty, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        // Clearing a missing item is not an error.
        var result = outcome.Value;
        return result.ExitCode == 0 || string.IsNullOrWhiteSpace(result.StandardError)
            ? Result.Success()
            : Failure(result);
    }

    private static bool IsOwn(SecretReference reference) =>
        reference.Provider == ProviderName && SecretKeys.IsValid(reference.Key);

    private static string[] Attributes(SecretReference reference) =>
        [ApplicationAttribute, ApplicationValue, KeyAttribute, reference.Key];

    private static Error Failure(SecretToolOutcome outcome) =>
        SecretStoreErrors.Unavailable($"secret-tool exited with code {outcome.ExitCode}: {outcome.StandardError.Trim()}");

    private async Task<Result<SecretToolOutcome>> RunAsync(
        string[] arguments,
        ReadOnlyMemory<char> standardInput,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Result<SecretToolOutcome>.Cancelled();
        }

        try
        {
            var outcome = await _runner.RunAsync(arguments, standardInput, cancellationToken).ConfigureAwait(false);
            return outcome.ExecutableMissing
                ? SecretStoreErrors.Unavailable("secret-tool was not found; install the libsecret-tools package.")
                : outcome;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Result<SecretToolOutcome>.Cancelled();
        }
    }
}
