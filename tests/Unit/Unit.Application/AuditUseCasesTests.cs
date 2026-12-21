using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Audit;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Reading, clearing and configuring the audit trail (RN-MDA-009, ADR-MDA-016).</summary>
public sealed class AuditUseCasesTests
{
    private readonly InMemoryAuditRepository _audit = new();
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AuditUseCases UseCases() => new(
        new AuditSettingsStore(_preferences),
        new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        _audit);

    private void Add(ConnectionId? connection, string operation, AuditOutcome outcome, int minutesAgo, string? details = null) =>
        _audit.Items.Add(new AuditEvent(Guid.NewGuid(), connection, operation, "main.t", outcome, _time.GetUtcNow().AddMinutes(-minutesAgo), Guid.NewGuid(), details));

    [Fact]
    public async Task List_FiltersByConnectionOutcomeAndOperation_NewestFirst()
    {
        var a = new ConnectionId(Guid.NewGuid());
        var b = new ConnectionId(Guid.NewGuid());
        Add(a, "query.execute", AuditOutcome.Succeeded, 3);
        Add(a, "admin.table.drop", AuditOutcome.Blocked, 2, "{\"env\":\"Production\",\"risk\":null}");
        Add(b, "data.edit", AuditOutcome.Failed, 1);
        var useCases = UseCases();

        var all = await useCases.ListAsync(new AuditFilter(), 0, 50, Ct);
        var ofA = await useCases.ListAsync(new AuditFilter(a.Value), 0, 50, Ct);
        var blocked = await useCases.ListAsync(new AuditFilter(null, "Blocked"), 0, 50, Ct);
        var admin = await useCases.ListAsync(new AuditFilter(null, null, "admin."), 0, 50, Ct);

        Assert.Equal(["data.edit", "admin.table.drop", "query.execute"], all.Value.Select(e => e.Operation));
        Assert.Equal(2, ofA.Value.Count);
        Assert.Equal("admin.table.drop", Assert.Single(blocked.Value).Operation);
        Assert.Single(admin.Value);
        Assert.Equal([new KeyValuePair<string, string>("env", "Production")], blocked.Value[0].Details);
    }

    [Fact]
    public async Task List_RejectsAnUnknownOutcome_AndPages()
    {
        for (var i = 0; i < 5; i++)
        {
            Add(null, "query.execute", AuditOutcome.Succeeded, i);
        }

        var useCases = UseCases();

        Assert.Equal("audit.outcome_invalid", (await useCases.ListAsync(new AuditFilter(null, "Nope"), 0, 10, Ct)).Error!.Code);
        Assert.Equal(2, (await useCases.ListAsync(new AuditFilter(), 3, 10, Ct)).Value.Count);
    }

    [Fact]
    public async Task Clear_RemovesOnlyTheConnectionsEvents_OrEverything()
    {
        var a = new ConnectionId(Guid.NewGuid());
        Add(a, "query.execute", AuditOutcome.Succeeded, 1);
        Add(null, "query.execute", AuditOutcome.Succeeded, 2);
        var useCases = UseCases();

        Assert.Equal(1, (await useCases.ClearAsync(a.Value, Ct)).Value);
        Assert.Single(_audit.Items);
        Assert.Equal(1, (await useCases.ClearAsync(null, Ct)).Value);
        Assert.Empty(_audit.Items);
    }

    [Fact]
    public async Task Settings_RoundTrip_ValidateRange_AndApplyTheRetention()
    {
        var useCases = UseCases();
        Assert.Equal(new AuditSettingsDto(true, 7, 1_500), (await useCases.GetSettingsAsync(Ct)).Value);
        Add(null, "query.execute", AuditOutcome.Succeeded, 60 * 24 * 3);

        Assert.True((await useCases.SaveSettingsAsync(new AuditSettingsDto(false, 1, 100), Ct)).IsSuccess);

        Assert.Equal(new AuditSettingsDto(false, 1, 100), (await useCases.GetSettingsAsync(Ct)).Value);
        Assert.Empty(_audit.Items);
        Assert.Equal("audit.settings_out_of_range", (await useCases.SaveSettingsAsync(new AuditSettingsDto(true, 0, 100), Ct)).Error!.Code);
        Assert.Equal("audit.settings_out_of_range", (await useCases.SaveSettingsAsync(new AuditSettingsDto(true, 7, 5), Ct)).Error!.Code);
    }
}
