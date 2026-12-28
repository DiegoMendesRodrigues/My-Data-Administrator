using System.Globalization;
using System.Text;
using System.Threading.Channels;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.PostgreSql.DebuggerPoc;

// Proof of concept of the instrumentation debugger (ADR-MDA-091, Sprint 104). It is not product code: the functions are
// marked by hand, and the scanner that will mark them is Sprint 105.

/// <summary>Where the target is stopped.</summary>
internal sealed record Stop(int Line, long LineHit, long Step, string Variables);

/// <summary>A disposable database on the server named by <c>MDA_TEST_PG_DEBUG</c>.</summary>
internal sealed class DebuggerPocDatabase : IAsyncDisposable
{
    private readonly string _admin;
    private readonly string _name;

    private DebuggerPocDatabase(string admin, string name)
    {
        _admin = admin;
        _name = name;
        ConnectionString = new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString;
    }

    public string ConnectionString { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<DebuggerPocDatabase> CreateAsync()
    {
        var variable = Environment.GetEnvironmentVariable("MDA_TEST_PG_DEBUG");
        if (string.IsNullOrWhiteSpace(variable))
        {
            Assert.Skip("MDA_TEST_PG_DEBUG is not set: the debugger proof of concept runs in its own workflow.");
        }

        var admin = new NpgsqlConnectionStringBuilder(variable) { Pooling = false }.ConnectionString;
        var name = "mda_dbg_" + Guid.NewGuid().ToString("N")[..12];
        await ExecuteAsync(admin, $"CREATE DATABASE {name}");
        return new DebuggerPocDatabase(admin, name);
    }

    public async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    public Task RunAsync(string sql) => ExecuteAsync(ConnectionString, sql);

    public async ValueTask DisposeAsync() => await ExecuteAsync(_admin, $"DROP DATABASE IF EXISTS {_name} WITH (FORCE)");

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }
}

/// <summary>A function whose statement lines start with <c>@</c>.</summary>
internal sealed record MarkedFunction(string Name, string Arguments, string Returns, string Variables, string Body)
{
    private string Lines => Body.ReplaceLineEndings("\n");

    public string Original => Create("public", Lines.Replace("@", " ", StringComparison.Ordinal));

    public IEnumerable<int> StatementLines =>
        Lines.Split('\n').Select((text, index) => (text, index)).Where(l => l.text.StartsWith('@')).Select(l => l.index + 1);

    /// <summary>The line, one based, of the first statement that contains the text.</summary>
    public int LineOf(string text) =>
        Array.FindIndex(Lines.Split('\n'), l => l.Contains(text, StringComparison.Ordinal)) + 1;

    // Each probe is written on the line of its statement, so the line numbers of errors do not move.
    public string Instrumented(int space)
    {
        var lines = Lines.Split('\n');
        var values = string.Join(", ", Variables.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(v => $"'{v}', {v}"));
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].StartsWith('@'))
            {
                lines[i] = string.Create(CultureInfo.InvariantCulture,
                    $" mda_probe := pg_temp.mda_hit({space}, {i + 1}, jsonb_build_object({values})); {lines[i][1..]}");
            }
            else if (lines[i].TrimStart().StartsWith("DECLARE", StringComparison.Ordinal))
            {
                lines[i] += " mda_probe boolean;";
            }
        }

        // A body without DECLARE gets one on the line of its first BEGIN.
        if (!lines.Any(l => l.TrimStart().StartsWith("DECLARE", StringComparison.Ordinal)))
        {
            var begin = Array.FindIndex(lines, l => l.TrimStart().StartsWith("BEGIN", StringComparison.Ordinal));
            lines[begin] = "DECLARE mda_probe boolean; " + lines[begin];
        }

        return Create("pg_temp", string.Join('\n', lines));
    }

    private string Create(string schema, string body) =>
        $"CREATE FUNCTION {schema}.{Name}({Arguments}) RETURNS {Returns} LANGUAGE plpgsql AS $body${body}$body$";
}

/// <summary>
/// The two sessions of a debugging: the target runs the instrumented copy inside a transaction that is rolled back, and the
/// control session holds the advisory locks the probes wait on. Every gate has two keys used in turn, so releasing the one the
/// target waits on cannot let it pass the next stop too.
/// </summary>
internal sealed class PocDebugger : IAsyncDisposable
{
    private const string Helper = """
        CREATE FUNCTION pg_temp.mda_hit(space int, line int, variables jsonb) RETURNS boolean LANGUAGE plpgsql AS $mda$
        DECLARE line_hit bigint; step bigint;
        BEGIN
          step := nextval('pg_temp.mda_step');
          line_hit := nextval(format('pg_temp.mda_line_%s', line)::regclass);
          RAISE NOTICE 'MDA|%|%|%|%', line, line_hit, step, variables;
          PERFORM pg_advisory_lock_shared(space, 10 + line * 2 + (line_hit % 2)::int);
          PERFORM pg_advisory_unlock_shared(space, 10 + line * 2 + (line_hit % 2)::int);
          PERFORM pg_advisory_lock_shared(space, 1 + (step % 2)::int);
          PERFORM pg_advisory_unlock_shared(space, 1 + (step % 2)::int);
          -- The control session holds this key while it lives; without it nobody can stop the target any more.
          IF pg_try_advisory_lock_shared(space, 0) THEN
            PERFORM pg_advisory_unlock_shared(space, 0);
            RAISE EXCEPTION USING ERRCODE = 'query_canceled', MESSAGE = 'mda debugger gone';
          END IF;
          RETURN true;
        END $mda$
        """;

    private readonly Channel<Stop> _probes = Channel.CreateUnbounded<Stop>();
    private readonly HashSet<int> _held = [];
    private readonly HashSet<int> _breakpoints = [];
    private readonly int _space = Random.Shared.Next(1, int.MaxValue);
    private bool _stepping;

    private PocDebugger(NpgsqlConnection target, NpgsqlConnection control)
    {
        Target = target;
        Control = control;
        target.Notice += (_, e) =>
        {
            var parts = e.Notice.MessageText.Split('|', 5);
            if (parts.Length == 5 && parts[0] == "MDA")
            {
                _probes.Writer.TryWrite(new Stop(
                    int.Parse(parts[1], CultureInfo.InvariantCulture),
                    long.Parse(parts[2], CultureInfo.InvariantCulture),
                    long.Parse(parts[3], CultureInfo.InvariantCulture),
                    parts[4]));
            }
        };
    }

    public NpgsqlConnection Target { get; }

    public NpgsqlConnection Control { get; }

    public Task<object?> Running { get; private set; } = Task.FromResult<object?>(null);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<PocDebugger> PrepareAsync(DebuggerPocDatabase database, MarkedFunction function)
    {
        var debugger = new PocDebugger(await database.OpenAsync(), await database.OpenAsync());
        await debugger.LockAsync(0);

        var setup = new StringBuilder("BEGIN; SET LOCAL statement_timeout = 0; SET LOCAL lock_timeout = 0; SET LOCAL client_min_messages = notice;");
        setup.Append("CREATE TEMP SEQUENCE mda_step;");
        foreach (var line in function.StatementLines)
        {
            setup.Append(CultureInfo.InvariantCulture, $"CREATE TEMP SEQUENCE mda_line_{line};");
        }

        setup.Append(Helper).Append(';').Append(function.Instrumented(debugger._space));
        await using var command = new NpgsqlCommand(setup.ToString(), debugger.Target);
        await command.ExecuteNonQueryAsync(Ct);
        return debugger;
    }

    public void Start(string call, CancellationToken cancellationToken)
    {
        var command = new NpgsqlCommand(call, Target) { CommandTimeout = 0 };
        Running = command.ExecuteScalarAsync(cancellationToken);
    }

    public async Task BreakAtAsync(int line)
    {
        _breakpoints.Add(line);
        await LockAsync(LineKey(line, 0));
        await LockAsync(LineKey(line, 1));
    }

    public async Task StepFromTheStartAsync()
    {
        _stepping = true;
        await LockAsync(1);
        await LockAsync(2);
    }

    /// <summary>Waits until the target is waiting on a gate, and says where; null when the call ended.</summary>
    public async Task<Stop?> NextStopAsync()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        Stop? last = null;
        while (!Running.IsCompleted)
        {
            while (_probes.Reader.TryRead(out var probe))
            {
                last = probe;
            }

            if (last is not null && await IsWaitingAsync())
            {
                // The notice of the gate it waits on may have arrived after the drain above.
                while (_probes.Reader.TryRead(out var probe))
                {
                    last = probe;
                }

                return last;
            }

            await Task.Delay(20, limit.Token);
        }

        return null;
    }

    public async Task StepAsync(Stop stop)
    {
        _stepping = true;
        await ReacquireAsync(stop);
        await UnlockAsync(1 + (int)(stop.Step % 2));
        await UnlockAsync(LineKey(stop.Line, (int)(stop.LineHit % 2)));
    }

    public async Task ContinueAsync(Stop stop)
    {
        _stepping = false;
        await ReacquireAsync(stop);
        await UnlockAsync(1);
        await UnlockAsync(2);
        await UnlockAsync(LineKey(stop.Line, (int)(stop.LineHit % 2)));
    }

    public async Task PauseAsync()
    {
        _stepping = true;
        await LockAsync(1);
        await LockAsync(2);
    }

    public async Task RollbackAsync()
    {
        await using var command = new NpgsqlCommand("ROLLBACK", Target);
        await command.ExecuteNonQueryAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await Control.DisposeAsync();
        await Target.DisposeAsync();
    }

    private static int LineKey(int line, int parity) => 10 + (line * 2) + parity;

    // While the target is stopped, the control session takes back every key released before, except the ones it waits on now.
    private async Task ReacquireAsync(Stop stop)
    {
        foreach (var line in _breakpoints)
        {
            await LockAsync(LineKey(line, 0));
            await LockAsync(LineKey(line, 1));
        }

        if (_stepping)
        {
            await LockAsync(1);
            await LockAsync(2);
        }
    }

    private async Task<bool> IsWaitingAsync()
    {
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_locks WHERE pid = $1 AND locktype = 'advisory' AND NOT granted", Control);
        command.Parameters.Add(new NpgsqlParameter { Value = Target.ProcessID });
        return (long)(await command.ExecuteScalarAsync(Ct))! > 0;
    }

    private async Task LockAsync(int key)
    {
        if (_held.Add(key))
        {
            await AdvisoryAsync("pg_advisory_lock", key);
        }
    }

    private async Task UnlockAsync(int key)
    {
        if (_held.Remove(key))
        {
            await AdvisoryAsync("pg_advisory_unlock", key);
        }
    }

    private async Task AdvisoryAsync(string function, int key)
    {
        await using var command = new NpgsqlCommand($"SELECT {function}($1, $2)", Control);
        command.Parameters.Add(new NpgsqlParameter { Value = _space });
        command.Parameters.Add(new NpgsqlParameter { Value = key });
        await command.ExecuteNonQueryAsync(Ct);
    }
}
