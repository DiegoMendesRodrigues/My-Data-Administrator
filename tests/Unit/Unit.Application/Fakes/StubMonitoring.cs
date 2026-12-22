using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.UnitTests.Application.Fakes;

/// <summary>A monitoring provider whose commands are named after what they read, so a fake executor can answer them.</summary>
internal sealed class StubMonitoring : IMonitoringProvider
{
    public string Origin => "server";

    public DatabaseCommand BuildSessionsCommand() => Read("sessions");

    public DatabaseCommand BuildLocksCommand() => Read("locks");

    public DatabaseCommand BuildMetricsCommand() => Read("metrics");

    public DatabaseCommand BuildTopQueriesCommand() => Read("top");

    public DatabaseCommand? BuildIndexFindingsCommand() => HasIndexFindings ? Read("indexes") : null;

    public bool HasIndexFindings { get; set; } = true;

    public Result<PlanScript> BuildPlanScript(string statement) =>
        new PlanScript([Read("plan-on")], Read("plan: " + statement), [Read("plan-off")]);

    public Result<DatabaseCommand> BuildKillCommand(string targetSessionId) =>
        targetSessionId.All(char.IsAsciiDigit)
            ? new DatabaseCommand("kill " + targetSessionId, new Dictionary<string, object?>(), null, false)
            : Error.Validation("monitor.session_id_invalid", "bad id");

    private static DatabaseCommand Read(string text) => new(text, new Dictionary<string, object?>(), null, true);
}
