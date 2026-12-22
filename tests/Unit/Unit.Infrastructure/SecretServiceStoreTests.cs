using System.Runtime.Versioning;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.Security.Linux;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.UnitTests.Infrastructure;

// The adapter only runs on Linux in the app; with a fake runner its logic is testable anywhere.
#pragma warning disable CA1416
[SupportedOSPlatform("linux")]
public sealed class SecretServiceStoreTests
{
    private const string Secret = "p@ss w0rd;'\"$(rm -rf)";
    private readonly FakeRunner _runner = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SecretServiceStore Store => new(_runner);

    [Fact]
    public async Task Store_SendsSecretOnStdinAndNeverInArguments()
    {
        var reference = (await Store.StoreAsync(Secret.AsMemory(), Ct)).Value;

        var call = Assert.Single(_runner.Calls);
        Assert.Equal("store", call.Arguments[0]);
        Assert.Equal(Secret, call.StandardInput);
        Assert.DoesNotContain(call.Arguments, a => a.Contains("p@ss", StringComparison.Ordinal));
        Assert.Equal(SecretServiceStore.ProviderName, reference.Provider);
        Assert.True(SecretKeys.IsValid(reference.Key));
        Assert.Equal(["application", "my-data-administrator", "key", reference.Key], call.Arguments.TakeLast(4));
    }

    [Fact]
    public void TheToolIsFoundOnlyInTheAbsoluteFoldersOfThePath()
    {
        Assert.Equal("/usr/bin/secret-tool", SecretToolRunner.Find(".:bin::/opt/x:/usr/bin/", p => p != "/opt/x/secret-tool"));
        Assert.Null(SecretToolRunner.Find(".:bin", _ => true));
        Assert.Null(SecretToolRunner.Find(null, _ => true));
    }

    [Fact]
    public async Task Acquire_ReturnsLeaseWithStdout()
    {
        _runner.Next = new SecretToolOutcome(false, 0, Secret, string.Empty);
        var reference = new SecretReference(SecretServiceStore.ProviderName, SecretKeys.New());

        using var lease = (await Store.AcquireAsync(reference, Ct)).Value;

        Assert.Equal(Secret, new string(lease.Value.Span));
        Assert.Equal(["lookup", "application", "my-data-administrator", "key", reference.Key], _runner.Calls.Single().Arguments);
        Assert.Equal(string.Empty, _runner.Calls.Single().StandardInput);
    }

    [Fact]
    public async Task Acquire_MissingItem_IsNotFound()
    {
        _runner.Next = new SecretToolOutcome(false, 1, string.Empty, string.Empty);

        var result = await Store.AcquireAsync(new SecretReference(SecretServiceStore.ProviderName, SecretKeys.New()), Ct);

        Assert.Equal("secret.not_found", result.Error!.Code);
    }

    [Fact]
    public async Task MissingExecutable_IsDependencyErrorWithInstallHint()
    {
        _runner.Next = SecretToolOutcome.Missing;

        var result = await Store.StoreAsync(Secret.AsMemory(), Ct);

        Assert.Equal(ErrorCategory.Dependency, result.Error!.Category);
        Assert.Contains("libsecret-tools", result.Error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeyringFailure_IsDependencyErrorWithoutSecret()
    {
        _runner.Next = new SecretToolOutcome(false, 1, string.Empty, "Cannot autolaunch D-Bus without X11 $DISPLAY");

        var result = await Store.StoreAsync(Secret.AsMemory(), Ct);

        Assert.Equal("secret.store_unavailable", result.Error!.Code);
        Assert.DoesNotContain("p@ss", result.Error.Detail ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Delete_MissingItemSucceeds()
    {
        _runner.Next = new SecretToolOutcome(false, 1, string.Empty, string.Empty);

        var result = await Store.DeleteAsync(new SecretReference(SecretServiceStore.ProviderName, SecretKeys.New()), Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal("clear", _runner.Calls.Single().Arguments[0]);
    }

    [Theory]
    [InlineData("windows-credential-manager", "0123456789abcdef0123456789abcdef")]
    [InlineData("secret-service", "../../etc/passwd")]
    [InlineData("secret-service", "0123456789ABCDEF0123456789ABCDEF")]
    public async Task ForeignOrMalformedReference_IsRejectedWithoutRunningTheTool(string provider, string key)
    {
        var result = await Store.AcquireAsync(new SecretReference(provider, key), Ct);

        Assert.Equal("secret.invalid_reference", result.Error!.Code);
        Assert.Empty(_runner.Calls);
    }

    [Fact]
    public async Task EmptyOrHugeSecret_IsRejected()
    {
        Assert.Equal("secret.empty", (await Store.StoreAsync(ReadOnlyMemory<char>.Empty, Ct)).Error!.Code);
        var huge = new string('x', SecretServiceStore.MaxSecretLength + 1);
        Assert.Equal("secret.too_long", (await Store.StoreAsync(huge.AsMemory(), Ct)).Error!.Code);
        Assert.Empty(_runner.Calls);
    }

    [Fact]
    public async Task Cancellation_ReturnsCancelled()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var result = await Store.StoreAsync(Secret.AsMemory(), cts.Token);

        Assert.True(result.IsCancelled);
    }

    private sealed record Call(IReadOnlyList<string> Arguments, string StandardInput);

    private sealed class FakeRunner : ISecretToolRunner
    {
        public List<Call> Calls { get; } = [];

        public SecretToolOutcome Next { get; set; } = new(false, 0, string.Empty, string.Empty);

        public Task<SecretToolOutcome> RunAsync(
            IReadOnlyList<string> arguments,
            ReadOnlyMemory<char> standardInput,
            CancellationToken cancellationToken)
        {
            Calls.Add(new Call([.. arguments], new string(standardInput.Span)));
            return Task.FromResult(Next);
        }
    }
}
#pragma warning restore CA1416
