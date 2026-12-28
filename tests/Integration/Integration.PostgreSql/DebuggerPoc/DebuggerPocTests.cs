using Npgsql;

namespace MyDataAdministrator.IntegrationTests.PostgreSql.DebuggerPoc;

/// <summary>The proof of concept of ADR-MDA-091 (Sprint 104): what has to be true on PostgreSQL 13 to 17 to go on.</summary>
public sealed class DebuggerPocTests : IAsyncLifetime
{
    private static readonly MarkedFunction Totals = new("totals", "p_count int", "int", "p_count, total, changed", """

        DECLARE
          total int := 0;
          changed int;
        BEGIN
          FOR i IN 1..p_count LOOP
        @   total := total + i;
          END LOOP;
        @ UPDATE items SET value = value + 1;
        @ GET DIAGNOSTICS changed = ROW_COUNT;
        @ IF NOT FOUND THEN
        @   RETURN -1;
          END IF;
        @ RETURN total * 100 + changed;
        END
        """);

    private DebuggerPocDatabase _database = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await DebuggerPocDatabase.CreateAsync();
        await _database.RunAsync($"CREATE TABLE items (value int); INSERT INTO items VALUES (1), (2), (3); {Totals.Original}");
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    [Fact]
    public async Task TheStopArrivesWhileTheCommandRuns_AndAProbeDoesNotChangeFoundOrRowCount()
    {
        await using var debugger = await PocDebugger.PrepareAsync(_database, Totals);
        var line = Totals.LineOf("GET DIAGNOSTICS");
        await debugger.BreakAtAsync(line);
        debugger.Start("SELECT pg_temp.totals(4)", Ct);

        var stop = await debugger.NextStopAsync();

        Assert.Equal(line, stop!.Line);
        await Task.Delay(TimeSpan.FromSeconds(30), Ct);
        Assert.False(debugger.Running.IsCompleted);
        await debugger.ContinueAsync(stop);
        // 10 from the loop and 3 rows: the probes between UPDATE, GET DIAGNOSTICS and IF NOT FOUND changed nothing.
        Assert.Equal(1003, await debugger.Running);
        await debugger.RollbackAsync();
        await AssertNothingChangedAsync();
    }

    [Fact]
    public async Task ABreakpointInALoopStopsInEveryIteration()
    {
        await using var debugger = await PocDebugger.PrepareAsync(_database, Totals);
        var line = Totals.LineOf("total := total + i");
        await debugger.BreakAtAsync(line);
        debugger.Start("SELECT pg_temp.totals(25)", Ct);

        var totals = new List<string>();
        while (await debugger.NextStopAsync() is { } stop)
        {
            Assert.Equal(line, stop.Line);
            totals.Add(stop.Variables);
            await debugger.ContinueAsync(stop);
        }

        Assert.Equal(25, totals.Count);
        Assert.Contains("\"total\": 300", totals[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task SteppingStopsAtEveryStatement_AndABreakpointCanBeAddedWhileStopped()
    {
        await using var debugger = await PocDebugger.PrepareAsync(_database, Totals);
        await debugger.StepFromTheStartAsync();
        debugger.Start("SELECT pg_temp.totals(2)", Ct);

        var lines = new List<int>();
        var stop = await debugger.NextStopAsync();
        for (var i = 0; i < 3; i++)
        {
            lines.Add(stop!.Line);
            await debugger.StepAsync(stop);
            stop = await debugger.NextStopAsync();
        }

        var end = Totals.LineOf("RETURN total");
        await debugger.BreakAtAsync(end);
        await debugger.ContinueAsync(stop!);
        stop = await debugger.NextStopAsync();

        var body = Totals.LineOf("total := total + i");
        Assert.Equal([body, body, Totals.LineOf("UPDATE items")], lines);
        Assert.Equal(end, stop!.Line);
        await debugger.ContinueAsync(stop);
        Assert.Equal(303, await debugger.Running);
    }

    [Fact]
    public async Task ARunningFunctionCanBePaused_AndAbortedWithoutLeavingChanges()
    {
        var slow = new MarkedFunction("slow", "p_count int", "void", "p_count", """

            BEGIN
            @ UPDATE items SET value = value + 100;
              FOR i IN 1..p_count LOOP
            @   PERFORM pg_sleep(0.05);
              END LOOP;
            END
            """);
        await using var debugger = await PocDebugger.PrepareAsync(_database, slow);
        using var abort = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        debugger.Start("SELECT pg_temp.slow(600)", abort.Token);
        await Task.Delay(TimeSpan.FromSeconds(1), Ct);

        await debugger.PauseAsync();
        var stop = await debugger.NextStopAsync();

        Assert.Equal(slow.LineOf("pg_sleep"), stop!.Line);
        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => debugger.Running);
        await debugger.RollbackAsync();
        await AssertNothingChangedAsync();
    }

    [Fact]
    public async Task WhenTheControlSessionDies_TheTargetStopsEvenThroughWhenOthers()
    {
        var careless = new MarkedFunction("careless", "", "void", "", """

            BEGIN
              BEGIN
            @   UPDATE items SET value = value + 100;
            @   UPDATE items SET value = value + 100;
              EXCEPTION WHEN OTHERS THEN
                NULL;
              END;
            END
            """);
        await using var debugger = await PocDebugger.PrepareAsync(_database, careless);
        await debugger.BreakAtAsync(careless.LineOf("UPDATE items"));
        debugger.Start("SELECT pg_temp.careless()", Ct);
        Assert.NotNull(await debugger.NextStopAsync());

        await _database.RunAsync($"SELECT pg_terminate_backend({debugger.Control.ProcessID})");

        var error = await Assert.ThrowsAsync<PostgresException>(() => debugger.Running);
        Assert.Equal(PostgresErrorCodes.QueryCanceled, error.SqlState);
        await debugger.RollbackAsync();
        await AssertNothingChangedAsync();
    }

    [Fact]
    public async Task WhenTheTargetSessionDies_TheCallFails_AndNothingIsLeft()
    {
        await using var debugger = await PocDebugger.PrepareAsync(_database, Totals);
        await debugger.BreakAtAsync(Totals.LineOf("GET DIAGNOSTICS"));
        debugger.Start("SELECT pg_temp.totals(1)", Ct);
        Assert.NotNull(await debugger.NextStopAsync());

        await _database.RunAsync($"SELECT pg_terminate_backend({debugger.Target.ProcessID})");

        await Assert.ThrowsAnyAsync<NpgsqlException>(() => debugger.Running);
        await AssertNothingChangedAsync();
    }

    [Fact]
    public async Task AnErrorKeepsItsLineNumber()
    {
        var failing = new MarkedFunction("failing", "", "int", "n", """

            DECLARE
              n int := 0;
            BEGIN
            @ n := n + 1;

            @ RETURN n / (n - 1);
            END
            """);
        await _database.RunAsync(failing.Original);
        await using var connection = await _database.OpenAsync();
        await using var original = new NpgsqlCommand("SELECT public.failing()", connection);
        var expected = await Assert.ThrowsAsync<PostgresException>(() => original.ExecuteScalarAsync(Ct));

        await using var debugger = await PocDebugger.PrepareAsync(_database, failing);
        debugger.Start("SELECT pg_temp.failing()", Ct);
        var error = await Assert.ThrowsAsync<PostgresException>(() => debugger.Running);

        Assert.Equal(LineOfContext(expected), LineOfContext(error));
    }

    // Not a requirement: it records how an unassigned record behaves when a probe reads it, which decides Sprint 105.
    [Fact]
    public async Task AnUnassignedRecordIsReported()
    {
        await _database.RunAsync("""
            CREATE FUNCTION public.unassigned() RETURNS text LANGUAGE plpgsql AS $$
            DECLARE r record;
            BEGIN
              RETURN jsonb_build_object('r', r)::text;
            END $$
            """);
        await using var connection = await _database.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT public.unassigned()", connection);
        string outcome;
        try
        {
            outcome = "returns " + await command.ExecuteScalarAsync(Ct);
        }
        catch (PostgresException e)
        {
            outcome = $"fails with {e.SqlState}";
        }

        PocSummary.Write($"PostgreSQL {connection.PostgreSqlVersion.Major}: an unassigned record read whole {outcome}");
    }

    private static string LineOfContext(PostgresException error) =>
        System.Text.RegularExpressions.Regex.Match(error.Where ?? string.Empty, @"line (\d+)").Groups[1].Value;

    private async Task AssertNothingChangedAsync()
    {
        await using var connection = await _database.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT sum(value) FROM items", connection);
        Assert.Equal(6L, await command.ExecuteScalarAsync(Ct));
    }
}

/// <summary>Writes a finding to the summary of the workflow run.</summary>
internal static class PocSummary
{
    public static void Write(string line)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } path)
        {
            File.AppendAllText(path, "- " + line + Environment.NewLine);
        }
    }
}
