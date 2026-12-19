using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Engines.Connectivity;

namespace MyDataAdministrator.UnitTests.Connectivity;

public sealed class ConnectorRegistryTests
{
    [Fact]
    public void DuplicateIds_FailAtStartup_IgnoringCase()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ConnectorRegistry([new StubConnector("sqlite"), new StubConnector("SQLite")]));
        Assert.Contains("Duplicate", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BlankId_FailsAtStartup() =>
        Assert.Throws<InvalidOperationException>(() => new ConnectorRegistry([new StubConnector(" ")]));

    [Fact]
    public void Lookup_FindsRegisteredConnectors()
    {
        var a = new StubConnector("alpha");
        var b = new StubConnector("beta");
        var registry = new ConnectorRegistry([b, a]);

        Assert.True(registry.TryGet(new ConnectorId("ALPHA"), out var found));
        Assert.Same(a, found);
        Assert.Same(b, registry.GetRequired(new ConnectorId("beta")));
        Assert.False(registry.TryGet(new ConnectorId("gamma"), out _));
        Assert.Throws<KeyNotFoundException>(() => registry.GetRequired(new ConnectorId("gamma")));
        Assert.Equal(["ALPHA", "BETA"], registry.GetAll().Select(d => d.DisplayName));
    }
}
