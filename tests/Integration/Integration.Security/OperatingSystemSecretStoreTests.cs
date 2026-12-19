using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Security.Linux;
using MyDataAdministrator.Infrastructure.Security.Windows;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.IntegrationTests.Security;

/// <summary>
/// Round trips against the real store of the current OS. Skipped where the OS has no usable store
/// (another OS, a CI session without a credential store, Linux without a running keyring).
/// </summary>
public sealed class OperatingSystemSecretStoreTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WindowsCredentialManager_RoundTrip()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows only.");
            return;
        }

        await RoundTripAsync(new WindowsCredentialStore());
    }

    [Fact]
    public async Task WindowsCredentialManager_RejectsSecretAboveApiLimit()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows only.");
            return;
        }

        var store = new WindowsCredentialStore();
        var huge = new string('x', WindowsCredentialStore.MaxSecretLength + 1);

        Assert.Equal("secret.too_long", (await store.StoreAsync(huge.AsMemory(), Ct)).Error!.Code);
    }

    [Fact]
    public async Task SecretService_RoundTrip()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Skip("Linux only.");
            return;
        }

        await RoundTripAsync(new SecretServiceStore());
    }

    private static async Task RoundTripAsync(ISecretStore store)
    {
        const string secret = "Integração: p@ss;w0rd=\"x\"";
        var stored = await store.StoreAsync(secret.AsMemory(), Ct);
        Assert.SkipWhen(stored.Error?.Category == ErrorCategory.Dependency, $"No usable secret store: {stored.Error?.Detail}");
        var reference = stored.Value;

        try
        {
            using (var lease = (await store.AcquireAsync(reference, Ct)).Value)
            {
                Assert.Equal(secret, new string(lease.Value.Span));
            }

            Assert.True((await store.DeleteAsync(reference, Ct)).IsSuccess);
            Assert.Equal("secret.not_found", (await store.AcquireAsync(reference, Ct)).Error!.Code);
            Assert.True((await store.DeleteAsync(reference, Ct)).IsSuccess);
        }
        finally
        {
            await store.DeleteAsync(reference, CancellationToken.None);
        }
    }
}
