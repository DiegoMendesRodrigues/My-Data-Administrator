using System.Globalization;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using Npgsql;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>
/// Debugging with the pldebugger extension (ADR-MDA-091): the routine itself runs in a transaction of the target session and the
/// control session drives it. Continuing is a sequence of single steps, so that pause and breakpoints work while it runs.
/// </summary>
internal sealed class PostgreSqlExtensionDebugRun : IDebugRun
{
    private const string PortNotice = "PLDBGBREAK:";

    private readonly AdoNetSession _target;
    private readonly AdoNetSession _control;
    private readonly string _schema;
    private readonly uint _routine;
    private readonly bool _valuesHidden;
    private readonly (string Text, IReadOnlyList<string?> Values) _call;
    private readonly CancellationTokenSource _abort = new();
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _go = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<int> _port = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<IReadOnlyList<string>> _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<bool> _keep = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task<Result<Unit>> _running = Task.FromResult<Result<Unit>>(Unit.Value);
    private IReadOnlyList<int> _breakpoints = [];
    private volatile bool _pause;
    private int? _session;
    private bool _stopped;
    private bool _disposed;

    /// <param name="target">Session that runs the routine.</param>
    /// <param name="control">Session that drives it.</param>
    /// <param name="schema">Schema of the extension, already quoted.</param>
    /// <param name="routine">OID of the routine.</param>
    /// <param name="valuesHidden">Variables are not read.</param>
    /// <param name="call">The call and its arguments.</param>
    public PostgreSqlExtensionDebugRun(
        AdoNetSession target, AdoNetSession control, string schema, uint routine, bool valuesHidden,
        (string Text, IReadOnlyList<string?> Values) call) =>
        (_target, _control, _schema, _routine, _valuesHidden, _call) = (target, control, schema, routine, valuesHidden, call);

    public async Task<Result<Unit>> PrepareAsync(CancellationToken cancellationToken)
    {
        _running = _target.RunAsync<Unit>((connection, _, token) => RunAsync((NpgsqlConnection)connection, token), _abort.Token);
        await using var registration = cancellationToken.Register(_abort.Cancel);
        var first = await Task.WhenAny(_ready.Task, _running).ConfigureAwait(false);
        return first == _ready.Task ? Unit.Value : (await _running.ConfigureAwait(false)).Error ?? Ended();
    }

    public void SetBreakpoints(IReadOnlyCollection<int> lines) => Volatile.Write(ref _breakpoints, [.. lines]);

    public void Pause() => _pause = true;

    public async Task<Result<DebugStop>> ResumeAsync(DebugCommand command, CancellationToken cancellationToken)
    {
        if (_running.IsCompleted || _finished.Task.IsCompleted)
        {
            return await OutcomeAsync(cancellationToken).ConfigureAwait(false);
        }

        _pause = false;
        _stopped = false;
        await using var registration = cancellationToken.Register(_abort.Cancel);
        if (_session is null)
        {
            _go.TrySetResult();
            await Task.WhenAny(_port.Task, _finished.Task, _running).ConfigureAwait(false);
            if (!_port.Task.IsCompletedSuccessfully)
            {
                return await OutcomeAsync(cancellationToken).ConfigureAwait(false);
            }

            var attached = await ScalarAsync($"SELECT {_schema}.pldbg_attach_to_port($1)", _port.Task.Result, cancellationToken)
                .ConfigureAwait(false);
            if (attached.IsFailure)
            {
                return attached.Error;
            }

            _session = attached.Value;
            var first = await WaitAsync("pldbg_wait_for_breakpoint", cancellationToken).ConfigureAwait(false);
            if (first.Stop is null || command == DebugCommand.Step || Volatile.Read(ref _breakpoints).Contains(first.Stop.Value))
            {
                return await StopAsync(first, cancellationToken).ConfigureAwait(false);
            }
        }

        while (true)
        {
            var next = await WaitAsync("pldbg_step_over", cancellationToken).ConfigureAwait(false);
            if (next.Stop is not { } line || command == DebugCommand.Step || _pause || Volatile.Read(ref _breakpoints).Contains(line))
            {
                return await StopAsync(next, cancellationToken).ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                // It is stopped on the server, so ending the run has to abort it.
                _stopped = true;
                return Error.Cancelled;
            }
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
        // A stopped routine waits on the control session and only it can let it go.
        if (_stopped && _session is { } session && !_finished.Task.IsCompleted)
        {
            await ScalarAsync($"SELECT {_schema}.pldbg_abort_target($1)::int", session, CancellationToken.None).ConfigureAwait(false);
        }

        if (!_finished.Task.IsCompleted)
        {
            await _abort.CancelAsync().ConfigureAwait(false);
        }

        await _running.ConfigureAwait(false);
        _abort.Dispose();
    }

    private static Error Ended() => Error.Conflict("debug.ended", "The debugging already ended.");

    private async Task<Result<DebugStop>> OutcomeAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        return _finished.Task.IsCompletedSuccessfully && !_running.IsCompleted
            ? new DebugStop(true, 0, null, await _finished.Task.ConfigureAwait(false))
            : (await _running.ConfigureAwait(false)).Error ?? Ended();
    }

    private async Task<Result<DebugStop>> StopAsync((int? Stop, Error? Error) reached, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            _stopped = reached.Stop is not null;
            return Error.Cancelled;
        }

        if (reached.Error is { } error)
        {
            return error;
        }

        if (reached.Stop is not { } line)
        {
            return await OutcomeAsync(cancellationToken).ConfigureAwait(false);
        }

        _stopped = true;
        if (_valuesHidden)
        {
            return new DebugStop(false, line, "{}", []);
        }

        var variables = await _control.RunAsync<string>(
            async (connection, _, token) =>
            {
                await using var command = new NpgsqlCommand(
                    $"SELECT name, pg_catalog.left(value, 4096) FROM {_schema}.pldbg_get_variables($1)", (NpgsqlConnection)connection);
                command.Parameters.Add(new NpgsqlParameter { Value = _session!.Value });
                await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
                var values = new Dictionary<string, string?>(StringComparer.Ordinal);
                while (await reader.ReadAsync(token).ConfigureAwait(false))
                {
                    values[reader.GetString(0)] = reader.IsDBNull(1) ? null : reader.GetString(1);
                }

                return JsonSerializer.Serialize(values);
            },
            cancellationToken).ConfigureAwait(false);
        return variables.IsFailure ? variables.Error : new DebugStop(false, line, variables.Value, []);
    }

    // Waits for the next stop. The end of the call gives no answer to the control session, so its wait is then cancelled.
    private async Task<(int? Stop, Error? Error)> WaitAsync(string function, CancellationToken cancellationToken)
    {
        using var over = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var waiting = ScalarAsync($"SELECT linenumber FROM {_schema}.{function}($1)", _session!.Value, over.Token);
        await Task.WhenAny(waiting, _finished.Task, _running).ConfigureAwait(false);
        if (!waiting.IsCompleted)
        {
            await over.CancelAsync().ConfigureAwait(false);
            await waiting.ConfigureAwait(false);
            return (null, null);
        }

        var line = await waiting.ConfigureAwait(false);
        if (line.IsSuccess)
        {
            // pldebugger reports the line of the statement plus one.
            return (line.Value - 1, null);
        }

        // The target failing also breaks the wait; its own error says more.
        await Task.WhenAny(_running, _finished.Task, Task.Delay(TimeSpan.FromSeconds(2), cancellationToken)).ConfigureAwait(false);
        return _running.IsCompleted || _finished.Task.IsCompleted ? (null, null) : (null, line.Error);
    }

    private async Task<Result<int>> ScalarAsync(string sql, int argument, CancellationToken cancellationToken) =>
        await _control.RunAsync<int>(
            async (connection, _, token) =>
            {
                await using var command = new NpgsqlCommand(sql, (NpgsqlConnection)connection) { CommandTimeout = 0 };
                command.Parameters.Add(new NpgsqlParameter { Value = argument });
                return await command.ExecuteScalarAsync(token).ConfigureAwait(false) is int value ? value : 0;
            },
            cancellationToken).ConfigureAwait(false);

    // Everything happens in one transaction, which is undone when it is disposed without a commit.
    private async Task<Result<Unit>> RunAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        NoticeEventHandler handler = (_, e) =>
        {
            if (e.Notice.MessageText.StartsWith(PortNotice, StringComparison.Ordinal)
                && int.TryParse(e.Notice.MessageText.AsSpan(PortNotice.Length), CultureInfo.InvariantCulture, out var port))
            {
                _port.TrySetResult(port);
            }
        };
        connection.Notice += handler;
        try
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using (var setup = new NpgsqlCommand(
                "SET LOCAL statement_timeout = 0; SET LOCAL lock_timeout = 0; SET LOCAL idle_in_transaction_session_timeout = 0; " +
                "SET LOCAL client_min_messages = notice", connection))
            {
                await setup.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await using (var mark = new NpgsqlCommand($"SELECT {_schema}.pldbg_oid_debug($1)", connection))
            {
                mark.Parameters.Add(new NpgsqlParameter { Value = _routine, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Oid });
                await mark.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            _ready.TrySetResult();
            await _go.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            _finished.TrySetResult(await PostgreSqlDebugRun.ReadRowsAsync(connection, _call, cancellationToken).ConfigureAwait(false));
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
}
