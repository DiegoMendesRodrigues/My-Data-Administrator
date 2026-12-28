using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.Engines.Sql;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.PostgreSql;

/// <summary>
/// The debugger of ADR-MDA-091 on a real server, with the scanner of the SQL engine: by instrumentation, or with pldebugger
/// where <c>MDA_TEST_PG_PLDEBUGGER=true</c> says the server has it.
/// </summary>
public sealed class PostgreSqlDebugTests : IAsyncLifetime
{
    private const string Schema = """
        CREATE TABLE items (value int); INSERT INTO items VALUES (1), (2), (3);
        CREATE TYPE pair AS (a int, b text);
        CREATE FUNCTION public.totals(p_count int, p_bonus int DEFAULT 0) RETURNS int LANGUAGE plpgsql SET search_path = public AS $f$
        #variable_conflict use_variable
        DECLARE
          total int := p_bonus;
          changed int;
          r record;
          p pair;
        BEGIN
          FOR i IN 1..p_count LOOP
            total := total + i;
          END LOOP;
          UPDATE items SET value = value + 1;
          GET DIAGNOSTICS changed = ROW_COUNT;
          IF NOT FOUND THEN
            RETURN -1;
          END IF;
          FOR r IN SELECT value FROM items ORDER BY value LOOP
            total := total + CASE WHEN r.value > 2 THEN 1 ELSE 0 END;
          END LOOP;
          RETURN total * 100 + changed;
        END
        $f$;
        CREATE PROCEDURE public.bump(INOUT p_value int) LANGUAGE plpgsql AS $p$
        BEGIN
          UPDATE items SET value = value + p_value;
          p_value := p_value * 2;
        END $p$;
        CREATE FUNCTION public.definer() RETURNS int LANGUAGE plpgsql SECURITY DEFINER AS 'BEGIN RETURN 1; END';
        """;

    private static readonly bool Extension = Environment.GetEnvironmentVariable("MDA_TEST_PG_PLDEBUGGER") == "true";

    private readonly PostgreSqlServer _server = new();
    private readonly PostgreSqlConnector _connector = new(TimeProvider.System);
    private readonly RoutineInstrumenter _instrumenter = new();

    private readonly List<IDatabaseSession> _sessions = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IRoutineDebugProvider Debugger => _connector.Debugger!;

    public async ValueTask InitializeAsync()
    {
        await _server.InitializeAsync();
        await _server.SeedAsync(Schema);
        if (Extension)
        {
            await _server.SeedAsync("CREATE EXTENSION pldbgapi");
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync();
        }

        await _server.DisposeAsync();
    }

    [Fact]
    public async Task StopsStepsAndReadsVariables_ThenUndoesEverything()
    {
        var (run, lines) = await StartAsync("totals(p_count integer, p_bonus integer)", new(false, "3"), new(true, null));
        await using var debug = run;
        var update = lines[3];
        run.SetBreakpoints([update]);

        var stop = (await run.ResumeAsync(DebugCommand.Continue, Ct)).Value;

        Assert.Equal(update, stop.Line);
        using var variables = JsonDocument.Parse(stop.Variables!);
        Assert.Equal("6", variables.RootElement.GetProperty("total").GetString());
        var next = (await run.ResumeAsync(DebugCommand.Step, Ct)).Value;
        Assert.Equal(lines[4], next.Line);
        run.SetBreakpoints([]);
        var end = (await run.ResumeAsync(DebugCommand.Continue, Ct)).Value;
        Assert.True(end.Finished);
        Assert.Equal(["803"], end.Output);
        Assert.True((await run.FinishAsync(commit: false, Ct)).IsSuccess);
        Assert.Equal(6L, await SumAsync());
    }

    [Fact]
    public async Task ABreakpointInALoopStopsEveryTime_AndAFinishedRunCanBeKept()
    {
        var (run, lines) = await StartAsync("totals(p_count integer, p_bonus integer)", new(false, "4"), new(false, "1"));
        await using var debug = run;
        var body = lines[1];
        run.SetBreakpoints([body]);

        var hits = 0;
        var stop = (await run.ResumeAsync(DebugCommand.Continue, Ct)).Value;
        while (!stop.Finished)
        {
            Assert.Equal(body, stop.Line);
            hits++;
            stop = (await run.ResumeAsync(DebugCommand.Continue, Ct)).Value;
        }

        Assert.Equal(4, hits);
        Assert.True((await run.FinishAsync(commit: true, Ct)).IsSuccess);
        Assert.Equal(9L, await SumAsync());
    }

    [Fact]
    public async Task AProcedureWithAnOutValueRuns_AndLeavingItHalfwayUndoes()
    {
        var (run, lines) = await StartAsync("bump(INOUT p_value integer)", new DebugArgument(false, "5"));
        run.SetBreakpoints([lines[1]]);
        var stop = (await run.ResumeAsync(DebugCommand.Continue, Ct)).Value;
        Assert.Equal(lines[1], stop.Line);

        await run.DisposeAsync();

        Assert.Equal(6L, await SumAsync());
        var (second, _) = await StartAsync("bump(INOUT p_value integer)", new DebugArgument(false, "5"));
        await using var debug = second;
        var end = (await second.ResumeAsync(DebugCommand.Continue, Ct)).Value;
        Assert.Equal(["10"], end.Output);
    }

    [Fact]
    public async Task ASecurityDefinerRoutineIsRefused()
    {
        var session = await OpenAsync();

        var read = await Debugger.InspectAsync(session, Id("definer()"), Ct);

        Assert.Equal("debug.security_definer", read.Error!.Code);
    }

    private static string Id(string signature) =>
        $"{(signature.StartsWith("bump", StringComparison.Ordinal) ? "procedure" : "function")}/public/{Uri.EscapeDataString(signature)}";

    private async Task<(IDebugRun Run, IReadOnlyList<int> Lines)> StartAsync(string signature, params DebugArgument[] arguments)
    {
        var target = await OpenAsync();
        var control = await OpenAsync();
        var routine = await Debugger.InspectAsync(target, Id(signature), Ct);
        Assert.True(routine.IsSuccess, routine.Error?.Message);
        Assert.Equal(!Extension, routine.Value.Instrumented);
        var lines = _instrumenter.Instrument(routine.Value.Body, routine.Value.VariableNames, (_, _) => "true").Value.Lines;
        var run = await Debugger.StartAsync(
            target,
            control,
            routine.Value,
            arguments,
            probe => _instrumenter.Instrument(routine.Value.Body, routine.Value.VariableNames, probe),
            Ct);
        Assert.True(run.IsSuccess, run.Error?.Message);
        return (run.Value, lines);
    }

    private async Task<IDatabaseSession> OpenAsync()
    {
        var opened = await _connector.ConnectionFactory.OpenAsync(_server.Options(), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        _sessions.Add(opened.Value);
        return opened.Value;
    }

    private async Task<long> SumAsync()
    {
        await using var connection = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(_server.Admin.ConnectionString) { Database = _server.Database }.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT sum(value) FROM items", connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }
}
