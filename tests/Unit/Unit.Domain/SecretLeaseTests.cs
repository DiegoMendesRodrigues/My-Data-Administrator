using MyDataAdministrator.Security;

namespace MyDataAdministrator.UnitTests.Domain;

public sealed class SecretLeaseTests
{
    [Fact]
    public void Dispose_ClearsBufferAndBlocksAccess()
    {
        var buffer = "s3cret".ToCharArray();
        var lease = new SecretLease(buffer);
        Assert.Equal("s3cret", new string(lease.Value.Span));

        lease.Dispose();

        Assert.True(lease.IsDisposed);
        Assert.All(buffer, c => Assert.Equal('\0', c));
        Assert.Throws<ObjectDisposedException>(() => lease.Value);
        lease.Dispose();
    }

    [Fact]
    public void ToString_NeverRevealsSecret()
    {
        using var lease = new SecretLease("s3cret".ToCharArray());
        Assert.DoesNotContain("s3cret", lease.ToString(), StringComparison.Ordinal);
    }
}
