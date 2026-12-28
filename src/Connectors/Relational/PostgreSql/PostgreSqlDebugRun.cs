using System.Globalization;
using System.Text;
using System.Threading.Channels;
using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using Npgsql;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>
/// The two sessions of a debugging. Every gate has two advisory keys used in turn (the count comes from temporary sequences,
/// which an EXCEPTION block does not undo), so releasing the key the routine waits on cannot let it pass the next stop too.
/// </summary>
internal sealed class PostgreSqlDebugRun : IDebugRun
{
    private const string Helper = """
        CREATE FUNCTION pg_temp.mda_hit(space int, line int, variables pg_catalog.jsonb) RETURNS boolean LANGUAGE plpgsql AS $mda$
        DECLARE line_hit bigint; step bigint;
        BEGIN
          step := pg_catalog.nextval('pg_temp.mda_step');
          line_hit := pg_catalog.nextval(pg_catalog.format('pg_temp.mda_line_%s', line)::pg_catalog.regclass);
          RAISE NOTICE 'MDA%|%|%|%|%', space, line, line_hit, step,
            (SELECT COALESCE(pg_catalog.jsonb_object_agg(e.key, pg_catalog.left(e.value, 4096)), '{}')
             FROM pg_catalog.jsonb_each_text(variables) AS e);
          PERFORM pg_catalog.pg_advisory_lock_shared(space, 10 + line * 2 + (line_hit % 2)::int);
          PERFORM pg_catalog.pg_advisory_unlock_shared(space, 10 + line * 2 + (line_hit % 2)::int);
          PERFORM pg_catalog.pg_advisory_lock_shared(space, 1 + (step % 2)::int);
          PERFORM pg_catalog.pg_advisory_unlock_shared(space, 1 + (step % 2)::int);
          -- The control session holds this key while it lives; without it nobody could stop the routine again.
          IF pg_catalog.pg_try_advisory_lock_shared(space, 0) THEN
            PERFORM pg_catalog.pg_advisory_unlock_shared(space, 0);
            RAISE EXCEPTION USING ERRCODE = 'query_canceled', MESSAGE = 'debugger gone';
          END IF;
          RETURN true;
        END $mda$
        """;

    private readonly AdoNetSession _target;
    private readonly AdoNetSession _control;
    private readonly int _space;
    private readonly IReadOnlyList<int> _lines;
    private readonly string _copy;
    private readonly (string Text, IReadOnlyList<string?> Values) _call;
    private readonly Channel<Probe> _probes = Channel.CreateUnbounded<Probe>();
    private readonly CancellationTokenSource _abort = new();
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _go = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<IReadOnlyList<string>> _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<bool> _keep = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly HashSet<int> _held = [];
    private Task<Result<Unit>> _running = Task.FromResult<Result<Unit>>(Unit.Value);
    private IReadOnlyList<int> _breakpoints = [];
    private volatile bool _pause;
    private bool _stepping;
    private Probe? _stopped;
    private int _backend;
    private bool _disposed;

    public PostgreSqlDebugRun(
        AdoNetSession target, AdoNetSession control, int space, IReadOnlyList<int> lines, string copy,
        (string Text, IReadOnlyList<string?> Values) call) =>
        (_target, _control, _space, _lines, _copy, _call) = (target, control, space, lines, copy, call);

    public async Task<Result<Unit>> PrepareAsync(CancellationToken cancellationToken)
    {
        var alive = await LockAsync(0, cancellationToken).ConfigureAwait(false);
        if (alive.IsFailure)
        {
            return alive;
        }

        _running = _target.RunAsync<Unit>((connection, _, token) => RunAsync((NpgsqlConnection)connection, token), _abort.Token);
        await using var registration = cancellationToken.Register(_abort.Cancel);
        var first = await Task.WhenAny(_ready.Task, _running).ConfigureAwait(false);
        return first == _ready.Task ? Unit.Value : (await _running.ConfigureAwait(false)).Error ?? Ended();
    }

    public void SetBreakpoints(IReadOnlyCollection<int> lines) => Volatile.Write(ref _breakpoints, [.. lines.Where(_lines.Contains)]);

    public void Pause() => _pause = true;

    public async Task<Result<DebugStop>> ResumeAsync(DebugCommand command, CancellationToken cancellationToken)
    {
        if (_running.IsCompleted)
        {
            return (await _running.ConfigureAwait(false)).Error ?? Ended();
        }

        if (_finished.Task.IsCompletedSuccessfully)
        {
            return new DebugStop(true, 0, null, await _finished.Task.ConfigureAwait(false));
        }

        _pause = false;
        _stepping = command == DebugCommand.Step;
        var released = await ReleaseAsync(cancellationToken).ConfigureAwait(false);
        if (released.IsFailure)
        {
            return released.Error;
        }

        _go.TrySetResult();
        var applied = Volatile.Read(ref _breakpoints);
        Probe? last = null;
        while (true)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Error.Cancelled;
            }

            if (_running.IsCompleted)
            {
                return (await _running.ConfigureAwait(false)).Error ?? Ended();
            }

            if (_finished.Task.IsCompletedSuccessfully)
            {
                return new DebugStop(true, 0, null, await _finished.Task.ConfigureAwait(false));
            }

            var wanted = Volatile.Read(ref _breakpoints);
            var pausing = _pause && !_stepping;
            if (pausing || !ReferenceEquals(wanted, applied))
            {
                _stepping |= pausing;
                applied = wanted;
                var synced = await HoldAsync(cancellationToken).ConfigureAwait(false);
                if (synced.IsFailure)
                {
                    return synced.Error;
                }
            }

            while (_probes.Reader.TryRead(out var probe))
            {
                last = probe;
            }

            if (last is not null)
            {
                var waiting = await IsWaitingAsync(cancellationToken).ConfigureAwait(false);
                if (waiting.IsFailure)
                {
                    return waiting.Error;
                }

                if (waiting.Value)
                {
                    // The notice of the gate it waits on may have arrived after the drain above.
                    while (_probes.Reader.TryRead(out var probe))
                    {
                        last = probe;
                    }

                    _stopped = last;
                    return new DebugStop(false, last.Line, last.Variables, []);
                }
            }

            await Task.WhenAny(Task.Delay(20, cancellationToken), _running, _finished.Task).ConfigureAwait(false);
        }
    }

    public async Task<Result<Unit>> FinishAsync(bool commit, CancellationToken cancellationToken)
    {
        if (commit && _finished.Task.IsCompletedSuccessfully && !_running.IsCompleted)
        {
            _keep.TrySetResult(true);
            var kept = await _running.ConfigureAwait(false);
            await DisposeAsync().ConfigureAwait(false);
            return kept;
        }

        await DisposeAsync().ConfigureAwait(false);
        return commit ? Error.Conflict("debug.not_finished", "Only a finished routine can be kept.") : Unit.Value;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _keep.TrySetResult(false);
        _go.TrySetResult();
        if (!_finished.Task.IsCompleted)
        {
            await _abort.CancelAsync().ConfigureAwait(false);
        }

        await _running.ConfigureAwait(false);
        await ControlAsync("SELECT pg_catalog.pg_advisory_unlock_all()", null, CancellationToken.None).ConfigureAwait(false);
        _held.Clear();
        _abort.Dispose();
    }

    private static Error Ended() => Error.Conflict("debug.ended", "The debugging already ended.");

    private static int LineKey(int line, long hit) => 10 + (line * 2) + (int)(hit % 2);

    // Everything happens in one transaction, which is undone when it is disposed without a commit.
    private async Task<Result<Unit>> RunAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var prefix = string.Create(CultureInfo.InvariantCulture, $"MDA{_space}|");
        NoticeEventHandler handler = (_, e) =>
        {
            if (e.Notice.MessageText.StartsWith(prefix, StringComparison.Ordinal))
            {
                var parts = e.Notice.MessageText[prefix.Length..].Split('|', 4);
                _probes.Writer.TryWrite(new Probe(
                    int.Parse(parts[0], CultureInfo.InvariantCulture),
                    long.Parse(parts[1], CultureInfo.InvariantCulture),
                    long.Parse(parts[2], CultureInfo.InvariantCulture),
                    parts[3]));
            }
        };
        connection.Notice += handler;
        try
        {
            _backend = connection.ProcessID;
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            var setup = new StringBuilder(
                "SET LOCAL statement_timeout = 0; SET LOCAL lock_timeout = 0; SET LOCAL idle_in_transaction_session_timeout = 0; " +
                "SET LOCAL client_min_messages = notice; CREATE TEMP SEQUENCE mda_step;");
            foreach (var line in _lines)
            {
                setup.Append(CultureInfo.InvariantCulture, $"CREATE TEMP SEQUENCE mda_line_{line};");
            }

            await ExecuteAsync(connection, setup.ToString(), cancellationToken).ConfigureAwait(false);
            await ExecuteAsync(connection, Helper, cancellationToken).ConfigureAwait(false);
            // The server validates the marked body here: one it does not accept runs nothing.
            await ExecuteAsync(connection, _copy, cancellationToken).ConfigureAwait(false);
            _ready.TrySetResult();
            await _go.Task.WaitAsync(cancellationToken).ConfigureAwait(false);

            _finished.TrySetResult(await ReadRowsAsync(connection, _call, cancellationToken).ConfigureAwait(false));
            if (await _keep.Task.WaitAsync(cancellationToken).ConfigureAwait(false))
            {
                await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            }

            return Unit.Value;
        }
        finally
        {
            connection.Notice -= handler;
        }
    }

    /// <summary>Makes the call and reads up to 200 rows of its result, as text.</summary>
    internal static async Task<IReadOnlyList<string>> ReadRowsAsync(
        NpgsqlConnection connection, (string Text, IReadOnlyList<string?> Values) call, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(call.Text, connection) { CommandTimeout = 0 };
        foreach (var value in call.Values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = (object?)value ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Text });
        }

        var output = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (output.Count < 200 && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var row = Enumerable.Range(0, reader.FieldCount)
                .Select(i => reader.IsDBNull(i) ? "null" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture));
            output.Add(string.Join(", ", row));
        }

        return output;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    // While the routine is stopped or running: takes the keys of every breakpoint and, when stepping, the step keys.
    private async Task<Result<Unit>> HoldAsync(CancellationToken cancellationToken)
    {
        var breakpoints = Volatile.Read(ref _breakpoints);
        var wanted = breakpoints.SelectMany(line => new[] { LineKey(line, 0), LineKey(line, 1) }).ToHashSet();
        if (_stepping)
        {
            wanted.UnionWith([1, 2]);
        }

        foreach (var key in _held.Where(k => k >= 10 && !wanted.Contains(k)).ToList())
        {
            var unlocked = await UnlockAsync(key, cancellationToken).ConfigureAwait(false);
            if (unlocked.IsFailure)
            {
                return unlocked;
            }
        }

        foreach (var key in wanted)
        {
            var locked = await LockAsync(key, cancellationToken).ConfigureAwait(false);
            if (locked.IsFailure)
            {
                return locked;
            }
        }

        return Unit.Value;
    }

    // Lets the routine leave where it is, keeping every other gate closed.
    private async Task<Result<Unit>> ReleaseAsync(CancellationToken cancellationToken)
    {
        var held = await HoldAsync(cancellationToken).ConfigureAwait(false);
        if (held.IsFailure || _stopped is not { } stop)
        {
            return held;
        }

        _stopped = null;
        int[] release = _stepping ? [1 + (int)(stop.Step % 2), LineKey(stop.Line, stop.LineHit)] : [1, 2, LineKey(stop.Line, stop.LineHit)];
        foreach (var key in release)
        {
            var unlocked = await UnlockAsync(key, cancellationToken).ConfigureAwait(false);
            if (unlocked.IsFailure)
            {
                return unlocked;
            }
        }

        return Unit.Value;
    }

    private async Task<Result<bool>> IsWaitingAsync(CancellationToken cancellationToken) =>
        await _control.RunAsync<bool>(
            async (connection, _, token) =>
            {
                await using var command = new NpgsqlCommand(
                    "SELECT count(*) FROM pg_catalog.pg_locks WHERE pid = $1 AND locktype = 'advisory' AND NOT granted",
                    (NpgsqlConnection)connection);
                command.Parameters.Add(new NpgsqlParameter { Value = _backend });
                return (long)(await command.ExecuteScalarAsync(token).ConfigureAwait(false))! > 0;
            },
            cancellationToken).ConfigureAwait(false);

    private async Task<Result<Unit>> LockAsync(int key, CancellationToken cancellationToken)
    {
        if (!_held.Add(key))
        {
            return Unit.Value;
        }

        return await ControlAsync("SELECT pg_catalog.pg_advisory_lock($1, $2)", key, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<Unit>> UnlockAsync(int key, CancellationToken cancellationToken)
    {
        if (!_held.Remove(key))
        {
            return Unit.Value;
        }

        return await ControlAsync("SELECT pg_catalog.pg_advisory_unlock($1, $2)", key, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<Unit>> ControlAsync(string sql, int? key, CancellationToken cancellationToken) =>
        await _control.RunAsync<Unit>(
            async (connection, _, token) =>
            {
                await using var command = new NpgsqlCommand(sql, (NpgsqlConnection)connection);
                if (key is { } value)
                {
                    command.Parameters.Add(new NpgsqlParameter { Value = _space });
                    command.Parameters.Add(new NpgsqlParameter { Value = value });
                }

                await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                return Unit.Value;
            },
            cancellationToken).ConfigureAwait(false);

    private sealed record Probe(int Line, long LineHit, long Step, string Variables);
}
