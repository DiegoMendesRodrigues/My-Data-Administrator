using System.Globalization;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.PostgreSql.DebuggerPoc;

/// <summary>
/// The other mode of ADR-MDA-091: the pldebugger extension, attached to a function the user runs. It needs a server with the
/// plugin preloaded, said by <c>MDA_TEST_PG_PLDEBUGGER=true</c>.
/// </summary>
public sealed class PlDebuggerPocTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AFunctionIsStoppedSteppedAndAborted()
    {
        if (Environment.GetEnvironmentVariable("MDA_TEST_PG_PLDEBUGGER") != "true")
        {
            Assert.Skip("MDA_TEST_PG_PLDEBUGGER is not true: no server with pldebugger.");
        }

        await using var database = await DebuggerPocDatabase.CreateAsync();
        await database.RunAsync("""
            CREATE EXTENSION pldbgapi;
            CREATE FUNCTION public.twice(n int) RETURNS int LANGUAGE plpgsql AS $$
            DECLARE total int := 0;
            BEGIN
              total := n;
              total := total + n;
              RETURN total;
            END $$
            """);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        await using var target = await database.OpenAsync();
        await using var proxy = await database.OpenAsync();
        var port = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        target.Notice += (_, e) =>
        {
            if (e.Notice.MessageText.StartsWith("PLDBGBREAK:", StringComparison.Ordinal))
            {
                port.TrySetResult(int.Parse(e.Notice.MessageText["PLDBGBREAK:".Length..], CultureInfo.InvariantCulture));
            }
        };
        await ScalarAsync(target, "SELECT pldbg_oid_debug('public.twice(int)'::regprocedure)", limit.Token);
        var running = ScalarAsync(target, "SELECT public.twice(21)", limit.Token);

        var session = await ScalarAsync(proxy, $"SELECT pldbg_attach_to_port({await port.Task.WaitAsync(limit.Token)})", limit.Token);
        var first = await ScalarAsync(proxy, $"SELECT linenumber FROM pldbg_wait_for_breakpoint({session})", limit.Token);
        var second = await ScalarAsync(proxy, $"SELECT linenumber FROM pldbg_step_over({session})", limit.Token);
        var total = await ScalarAsync(proxy, $"SELECT value FROM pldbg_get_variables({session}) WHERE name = 'total'", limit.Token);

        PocSummary.Write($"pldebugger: stopped at line {first}, then {second}, with total = {total}");
        Assert.NotEqual(first, second);
        Assert.Equal("21", total);
        await ScalarAsync(proxy, $"SELECT pldbg_abort_target({session})", limit.Token);
        await Assert.ThrowsAnyAsync<Exception>(() => running);
    }

    private static async Task<object?> ScalarAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 0 };
        return await command.ExecuteScalarAsync(cancellationToken);
    }
}
