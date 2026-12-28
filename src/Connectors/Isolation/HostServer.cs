using System.Data;
using System.Data.Common;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace MyDataAdministrator.Connectors.Isolation;

/// <summary>
/// The side that runs inside the helper process (ADR-MDA-004 and ADR-MDA-039): it owns ONE driver connection and
/// executes the commands the parent already authorized. It knows no profile, vault, history or Security Engine,
/// writes nothing to disk and never logs SQL text, parameters or the connection string.
/// </summary>
public static class HostServer
{
    private const int HeartbeatMilliseconds = 1000;
    /// <summary>Test seam: stops the heartbeats, which is what a frozen process looks like to the parent.</summary>
    internal static volatile bool MuteHeartbeats;

    private static readonly HashSet<string> SchemaCollections = new(StringComparer.Ordinal) { "Tables", "Views", "Columns", "Procedures", "Indexes" };

    private const byte FailDriver = 0, FailCancelled = 1, FailProtocol = 2, FailClientLibrary = 3;

    /// <summary>
    /// Serves one parent over the named pipe <paramref name="pipeName"/>. The session token arrives by standard input
    /// (never by argument or environment). <paramref name="resolver"/> maps a provider id to a driver factory; an id
    /// it does not know is refused, so the host never loads an arbitrary assembly.
    /// </summary>
    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(string pipeName, Func<string, DbProviderFactory?> resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        var token = await Console.In.ReadLineAsync().ConfigureAwait(false);
        if (string.IsNullOrEmpty(token))
        {
            return 2;
        }

        // The parent died (standard input closed): the host ends by itself and never stays orphaned.
        _ = Task.Run(async () =>
        {
            while (await Console.In.ReadLineAsync().ConfigureAwait(false) is not null)
            {
            }

            Environment.Exit(3);
        });

        await using var server = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
            inBufferSize: 256 * 1024,
            outBufferSize: 256 * 1024);
        await server.WaitForConnectionAsync().ConfigureAwait(false);

        var hello = await Wire.ReadAsync(server, CancellationToken.None).ConfigureAwait(false);
        if (hello is null || hello[0] != Wire.Hello)
        {
            return 4;
        }

        var helloBody = Wire.Body(hello);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(helloBody.ReadString()), Encoding.UTF8.GetBytes(token)) || helloBody.ReadInt32() != Wire.ProtocolVersion)
        {
            return 4;
        }

        var session = new Session(server, resolver);
        await session.SendAsync(Wire.Build(Wire.HelloOk, w => w.Write(Wire.ProtocolVersion))).ConfigureAwait(false);
        return await session.LoopAsync().ConfigureAwait(false);
    }

    private sealed class Session(Stream channel, Func<string, DbProviderFactory?> resolver)
    {
        private readonly SemaphoreSlim _write = new(1, 1);
        private DbConnection? _connection;
        private DbTransaction? _transaction;
        private CancellationTokenSource? _running;
        private volatile bool _busy;
        private Timer? _heartbeat;

        public async Task SendAsync(byte[] payload)
        {
            await _write.WaitAsync().ConfigureAwait(false);
            try
            {
                await Wire.WriteAsync(channel, payload, CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                _write.Release();
            }
        }

        public async Task<int> LoopAsync()
        {
            _heartbeat = new Timer(_ => _ = BeatAsync(), null, HeartbeatMilliseconds, HeartbeatMilliseconds);
            while (await Wire.ReadAsync(channel, CancellationToken.None).ConfigureAwait(false) is { } frame)
            {
                switch (frame[0])
                {
                    case Wire.Cancel:
                        try
                        {
                            _running?.Cancel();
                        }
                        catch (ObjectDisposedException)
                        {
                            // The request ended at this very moment: there is nothing left to cancel.
                        }

                        break;
                    case Wire.Ping:
                        await SendAsync(Wire.Build(Wire.Pong)).ConfigureAwait(false);
                        break;
                    case Wire.Close:
                        await DisposeAllAsync().ConfigureAwait(false);
                        await SendAsync(Wire.Build(Wire.Ok)).ConfigureAwait(false);
                        return 0;
                    default:
                        if (_busy)
                        {
                            await SendAsync(FailFrame(FailProtocol, null, 0, "A request is already running.")).ConfigureAwait(false);
                            break;
                        }

                        _busy = true;
                        var cts = _running = new CancellationTokenSource();
                        _ = Task.Run(() => HandleAsync(frame, cts));
                        break;
                }
            }

            await DisposeAllAsync().ConfigureAwait(false);
            return 0;
        }

        private async Task BeatAsync()
        {
            if (_busy && !MuteHeartbeats)
            {
                try
                {
                    await SendAsync(Wire.Build(Wire.Heartbeat)).ConfigureAwait(false);
                }
                catch (IOException)
                {
                }
            }
        }

        private async Task HandleAsync(byte[] frame, CancellationTokenSource cts)
        {
            byte[] last;
            try
            {
                last = await DispatchAsync(frame, cts.Token).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                last = ToFail(e, cts.IsCancellationRequested);
            }

            // Released BEFORE the last frame: the parent may send the next request as soon as it receives it.
            _busy = false;
            _running = null;
            cts.Dispose();
            await SendAsync(last).ConfigureAwait(false);
        }

        private async Task<byte[]> DispatchAsync(byte[] frame, CancellationToken ct)
        {
            var r = Wire.Body(frame);
            switch (frame[0])
            {
                case Wire.Open:
                    return await OpenAsync(r.ReadString(), r.ReadString(), ct).ConfigureAwait(false);
                case Wire.Begin when _connection is not null && _transaction is null:
                    var isolation = r.ReadInt32();
                    _transaction = isolation < 0
                        ? await _connection.BeginTransactionAsync(ct).ConfigureAwait(false)
                        : await _connection.BeginTransactionAsync((IsolationLevel)isolation, ct).ConfigureAwait(false);
                    return Wire.Build(Wire.Ok);
                case Wire.Commit when _transaction is not null:
                    await _transaction.CommitAsync(ct).ConfigureAwait(false);
                    await DisposeTransactionAsync().ConfigureAwait(false);
                    return Wire.Build(Wire.Ok);
                case Wire.Rollback when _transaction is not null:
                    await _transaction.RollbackAsync(ct).ConfigureAwait(false);
                    await DisposeTransactionAsync().ConfigureAwait(false);
                    return Wire.Build(Wire.Ok);
                case Wire.Exec when _connection is not null:
                    return await ExecAsync(r, ct).ConfigureAwait(false);
                case Wire.Schema when _connection is not null:
                    return await SchemaAsync(r, ct).ConfigureAwait(false);
                default:
                    return FailFrame(FailProtocol, null, 0, "The request is not valid in this state.");
            }
        }

        private async Task<byte[]> OpenAsync(string providerId, string connectionString, CancellationToken ct)
        {
            if (_connection is not null)
            {
                return FailFrame(FailProtocol, null, 0, "The connection is already open.");
            }

            var factory = resolver(providerId);
            if (factory is null)
            {
                return FailFrame(FailProtocol, null, 0, "The provider is not allowed.");
            }

            var connection = factory.CreateConnection() ?? throw new InvalidOperationException("The provider created no connection.");
            try
            {
                connection.ConnectionString = connectionString;
                await connection.OpenAsync(ct).ConfigureAwait(false);
            }
            catch
            {
                await connection.DisposeAsync().ConfigureAwait(false);
                throw;
            }

            _connection = connection;
            var version = connection.ServerVersion;
            return Wire.Build(Wire.Ok, w => w.Write(version ?? string.Empty));
        }

        private async Task<byte[]> ExecAsync(BinaryReader r, CancellationToken ct)
        {
            var mode = r.ReadByte();
            var text = r.ReadString();
            var timeout = r.ReadInt32();
            var count = r.ReadInt32();
            await using var command = _connection!.CreateCommand();
            command.Transaction = _transaction;
            command.CommandText = text;
            command.CommandTimeout = timeout;
            for (var i = 0; i < count; i++)
            {
                var parameter = command.CreateParameter();
                parameter.ParameterName = r.ReadString();
                var dbType = r.ReadInt32();
                if (dbType >= 0)
                {
                    parameter.DbType = (DbType)dbType;
                }

                parameter.Value = ValueCodec.Read(r) ?? DBNull.Value;
                command.Parameters.Add(parameter);
            }

            await using var registration = ct.Register(() => TryCancel(command));
            switch (mode)
            {
                case Wire.ModeNonQuery:
                    var affected = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                    return Wire.Build(Wire.Done, w => { w.Write(affected); ValueCodec.Write(w, null, typeof(string)); });
                case Wire.ModeScalar:
                    var scalar = await command.ExecuteScalarAsync(ct).ConfigureAwait(false);
                    return Wire.Build(Wire.Done, w => { w.Write(-1); ValueCodec.Write(w, scalar, scalar is null ? typeof(string) : ValueCodec.WireType(scalar.GetType())); });
                default:
                    await using (var rows = await command.ExecuteReaderAsync(ct).ConfigureAwait(false))
                    {
                        return await StreamAsync(rows, ct).ConfigureAwait(false);
                    }
            }
        }

        /// <summary>Reads one schema collection of the driver, only of the ones the explorer needs.</summary>
        private async Task<byte[]> SchemaAsync(BinaryReader r, CancellationToken ct)
        {
            var collection = r.ReadString();
            var restrictions = new string?[Math.Clamp(r.ReadInt32(), 0, 4)];
            for (var i = 0; i < restrictions.Length; i++)
            {
                restrictions[i] = r.ReadBoolean() ? r.ReadString() : null;
            }

            if (!SchemaCollections.Contains(collection))
            {
                return FailFrame(FailProtocol, null, 0, "The schema collection is not allowed.");
            }

            var table = restrictions.Length == 0
                ? await _connection!.GetSchemaAsync(collection, ct).ConfigureAwait(false)
                : await _connection!.GetSchemaAsync(collection, restrictions, ct).ConfigureAwait(false);
            using (table)
            {
                await using var reader = table.CreateDataReader();
                return await StreamAsync(reader, ct).ConfigureAwait(false);
            }
        }

        private async Task<byte[]> StreamAsync(DbDataReader reader, CancellationToken ct)
        {
            do
            {
                var fields = reader.FieldCount;
                if (fields == 0)
                {
                    continue;
                }

                var types = new Type[fields];
                await SendAsync(Wire.Build(Wire.ResultStart, w =>
                {
                    w.Write(fields);
                    for (var i = 0; i < fields; i++)
                    {
                        types[i] = ValueCodec.WireType(reader.GetFieldType(i));
                        w.Write(reader.GetName(i));
                        w.Write(reader.GetDataTypeName(i));
                        w.Write(types[i].FullName!);
                    }
                })).ConfigureAwait(false);

                using var batch = new MemoryStream();
                using var writer = new BinaryWriter(batch);
                var rows = 0;
                while (await reader.ReadAsync(ct).ConfigureAwait(false))
                {
                    for (var i = 0; i < fields; i++)
                    {
                        ValueCodec.Write(writer, reader.IsDBNull(i) ? null : reader.GetValue(i), types[i]);
                    }

                    rows++;
                    if (rows == Wire.RowsPerBatch || batch.Length >= Wire.BatchBytes)
                    {
                        await FlushAsync(batch, writer, rows).ConfigureAwait(false);
                        rows = 0;
                    }
                }

                if (rows > 0)
                {
                    await FlushAsync(batch, writer, rows).ConfigureAwait(false);
                }

                await SendAsync(Wire.Build(Wire.ResultEnd)).ConfigureAwait(false);
            }
            while (await reader.NextResultAsync(ct).ConfigureAwait(false));

            var recordsAffected = reader.RecordsAffected;
            return Wire.Build(Wire.Done, w => { w.Write(recordsAffected); ValueCodec.Write(w, null, typeof(string)); });
        }

        private async Task FlushAsync(MemoryStream batch, BinaryWriter writer, int rows)
        {
            writer.Flush();
            await SendAsync(Wire.Build(Wire.Rows, w => { w.Write(rows); w.Write(batch.GetBuffer(), 0, (int)batch.Length); })).ConfigureAwait(false);
            batch.SetLength(0);
        }

        private static void TryCancel(DbCommand command)
        {
            try
            {
                command.Cancel();
            }
            catch (Exception e) when (e is NotSupportedException or InvalidOperationException or DbException)
            {
                // The driver cannot cancel now; the parent kills the host if it does not finish in time.
            }
        }

        private byte[] ToFail(Exception e, bool cancelRequested) => e switch
        {
            OperationCanceledException => FailFrame(FailCancelled, null, 0, "The operation was cancelled."),
            DbException db when cancelRequested && db.SqlState is null => FailFrame(FailCancelled, null, 0, "The operation was cancelled."),
            DbException db => FailFrame(FailDriver, db.SqlState, db.ErrorCode, db.Message),
            DllNotFoundException or BadImageFormatException or EntryPointNotFoundException =>
                FailFrame(FailClientLibrary, null, 0, "The native client library of the driver was not found or does not match this system."),
            _ => FailFrame(FailDriver, null, 0, e.GetType().Name),
        };

        private static byte[] FailFrame(byte kind, string? sqlState, int nativeCode, string message) =>
            Wire.Build(Wire.Fail, w =>
            {
                w.Write(kind);
                w.Write(sqlState ?? string.Empty);
                w.Write(nativeCode);
                w.Write(message);
            });

        private async Task DisposeTransactionAsync()
        {
            if (_transaction is not null)
            {
                await _transaction.DisposeAsync().ConfigureAwait(false);
                _transaction = null;
            }
        }

        private async Task DisposeAllAsync()
        {
            if (_heartbeat is not null)
            {
                await _heartbeat.DisposeAsync().ConfigureAwait(false);
            }

            await DisposeTransactionAsync().ConfigureAwait(false);
            if (_connection is not null)
            {
                await _connection.DisposeAsync().ConfigureAwait(false);
                _connection = null;
            }
        }
    }
}
