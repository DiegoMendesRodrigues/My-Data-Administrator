using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.UnitTests.Domain;

public sealed class IdentifierAndCapabilityTests
{
    [Fact]
    public void ConnectorId_ComparesIgnoringCaseAndTrims()
    {
        var a = new ConnectorId(" SQLite ");
        var b = new ConnectorId("sqlite");

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.Equal("SQLite", a.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void ConnectorId_RejectsBlank(string value) =>
        Assert.Throws<ArgumentException>(() => new ConnectorId(value));

    [Fact]
    public void GeneratedIdentifiers_AreUnique()
    {
        Assert.NotEqual(ConnectionId.New(), ConnectionId.New());
        Assert.NotEqual(SessionId.New(), SessionId.New());
        Assert.NotEqual(OperationId.New(), OperationId.New());
    }

    [Fact]
    public void Manifest_FindsCapabilityIgnoringCaseAndDefaultsToUnsupported()
    {
        var manifest = new CapabilityManifest("sqlite", "1.0.0", "3.47", [
            new CapabilityDescriptor(CapabilityKeys.QueryExecute, CapabilityState.Complete),
            new CapabilityDescriptor(CapabilityKeys.Transactions, CapabilityState.Partial, "No savepoints"),
        ]);

        Assert.Equal(CapabilityState.Complete, manifest.GetState("QUERY.EXECUTE"));
        Assert.Equal("No savepoints", manifest.Find(CapabilityKeys.Transactions)!.Explanation);
        Assert.Null(manifest.Find("missing"));
        Assert.Equal(CapabilityState.Unsupported, manifest.GetState("missing"));
    }

    [Theory]
    [InlineData(CapabilityState.Complete, true)]
    [InlineData(CapabilityState.Partial, true)]
    [InlineData(CapabilityState.ReadOnly, true)]
    [InlineData(CapabilityState.Unsupported, false)]
    [InlineData(CapabilityState.Unavailable, false)]
    public void IsUsable_ReflectsState(CapabilityState state, bool usable)
    {
        Assert.Equal(usable, state.IsUsable());
        Assert.Equal(usable, new CapabilityDescriptor("k", state).IsUsable);
    }
}
