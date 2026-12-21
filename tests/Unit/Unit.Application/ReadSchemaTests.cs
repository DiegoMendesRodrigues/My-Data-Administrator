using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Schema;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Reading the structure of the database of an open session (RF-MDA-040, ADR-MDA-025).</summary>
public sealed class ReadSchemaTests
{
    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Guid Open(params CapabilityDescriptor[] capabilities) =>
        _sessions.Add(_connector, false, capabilities).Session.Descriptor.SessionId.Value;

    [Fact]
    public async Task ReturnsTheSnapshotOfTheConnector_PassingTheSchemaFilter()
    {
        _connector.Schema = new SchemaSnapshot("fake", null, "db", [new("main", "t", [], null, [], [], [], [])], []);
        var session = Open(new CapabilityDescriptor(CapabilityKeys.SchemaRead, CapabilityState.Complete));

        var result = await new ReadSchemaUseCase(_sessions).ExecuteAsync(session, "main", Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal("t", Assert.Single(result.Value.Tables).Name);
        Assert.Equal("main", _connector.LastSchemaRead);
    }

    [Fact]
    public async Task ABlankSchemaMeansEverySchema()
    {
        var session = Open(new CapabilityDescriptor(CapabilityKeys.SchemaRead, CapabilityState.Complete));

        await new ReadSchemaUseCase(_sessions).ExecuteAsync(session, "  ", Ct);

        Assert.Null(_connector.LastSchemaRead);
    }

    [Fact]
    public async Task WithoutTheCapability_FailsAsUnsupported_AndNeverReads()
    {
        var session = Open(new CapabilityDescriptor(CapabilityKeys.SchemaRead, CapabilityState.Unsupported));

        var result = await new ReadSchemaUseCase(_sessions).ExecuteAsync(session, null, Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(MyDataAdministrator.BuildingBlocks.ErrorCategory.UnsupportedCapability, result.Error!.Category);
        Assert.Null(_connector.LastSchemaRead);
    }

    [Fact]
    public async Task UnknownSession_Fails()
    {
        var result = await new ReadSchemaUseCase(_sessions).ExecuteAsync(Guid.NewGuid(), null, Ct);

        Assert.True(result.IsFailure);
    }
}
