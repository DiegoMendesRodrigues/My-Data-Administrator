using System.Collections;
using System.Data.Common;
using System.Globalization;

namespace MyDataAdministrator.Connectors.Isolation;

/// <summary>Reads the result sets the host streams, batch by batch; stopping early cancels the rest in the host.</summary>
public sealed class RemoteDbDataReader : DbDataReader
{
    private readonly RemoteDbConnection _connection;
    private readonly CancellationTokenRegistration _registration;
    private string[] _names = [];
    private string[] _providerTypes = [];
    private Type[] _types = [];
    private List<object?[]> _batch = [];
    private int _index = -1;
    private bool _resultEnded;
    private bool _finished;
    private bool _closed;
    private bool _hasRows;
    private int _affected = -1;

    internal RemoteDbDataReader(RemoteDbConnection connection, CancellationTokenRegistration registration)
    {
        _connection = connection;
        _registration = registration;
    }

    /// <inheritdoc />
    public override int Depth => 0;

    /// <inheritdoc />
    public override int FieldCount => _names.Length;

    /// <inheritdoc />
    public override bool HasRows => _hasRows;

    /// <inheritdoc />
    public override bool IsClosed => _closed;

    /// <inheritdoc />
    public override int RecordsAffected => _affected;

    /// <inheritdoc />
    public override object this[int ordinal] => GetValue(ordinal);

    /// <inheritdoc />
    public override object this[string name] => GetValue(GetOrdinal(name));

    private HostProcess Host => _connection.Host;

    /// <summary>Sends a request that answers with result sets and returns the reader over them.</summary>
    internal static async Task<RemoteDbDataReader> SendAsync(RemoteDbConnection connection, byte[] request, CancellationToken cancellationToken)
    {
        var registration = cancellationToken.Register(connection.Host.RequestCancel);
        try
        {
            await connection.Host.SendAsync(request).ConfigureAwait(false);
            var reader = new RemoteDbDataReader(connection, registration);
            await reader.StartAsync().ConfigureAwait(false);
            connection.ActiveReader = reader;
            return reader;
        }
        catch
        {
            await registration.DisposeAsync().ConfigureAwait(false);
            connection.Host.RequestEnded();
            throw;
        }
    }

    internal async Task StartAsync()
    {
        var first = await Host.ReceiveAsync().ConfigureAwait(false);
        await BeginResultAsync(first).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override bool Read() => ReadAsync(CancellationToken.None).GetAwaiter().GetResult();

    /// <inheritdoc />
    public override Task<bool> ReadAsync(CancellationToken cancellationToken)
    {
        // Most rows are already here: no registration nor state machine for them.
        if (_index + 1 < _batch.Count)
        {
            _index++;
            return Task.FromResult(true);
        }

        return ReadNextBatchAsync(cancellationToken);
    }

    private async Task<bool> ReadNextBatchAsync(CancellationToken cancellationToken)
    {
        using var registration = cancellationToken.Register(Host.RequestCancel);
        while (true)
        {
            if (_index + 1 < _batch.Count)
            {
                _index++;
                return true;
            }

            if (_resultEnded || _finished)
            {
                return false;
            }

            await ReceiveBatchAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public override bool NextResult() => NextResultAsync(CancellationToken.None).GetAwaiter().GetResult();

    /// <inheritdoc />
    public override async Task<bool> NextResultAsync(CancellationToken cancellationToken)
    {
        using var registration = cancellationToken.Register(Host.RequestCancel);
        while (!_resultEnded && !_finished)
        {
            await ReceiveBatchAsync().ConfigureAwait(false);
        }

        if (_finished)
        {
            return false;
        }

        var next = await Host.ReceiveAsync().ConfigureAwait(false);
        await BeginResultAsync(next).ConfigureAwait(false);
        return !_finished;
    }

    /// <inheritdoc />
    public override bool IsDBNull(int ordinal) => Current(ordinal) is null;

    /// <inheritdoc />
    public override object GetValue(int ordinal) => Current(ordinal) ?? DBNull.Value;

    /// <inheritdoc />
    public override int GetValues(object[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var n = Math.Min(values.Length, FieldCount);
        for (var i = 0; i < n; i++)
        {
            values[i] = GetValue(i);
        }

        return n;
    }

    /// <inheritdoc />
    public override string GetName(int ordinal) => _names[ordinal];

    /// <inheritdoc />
    public override int GetOrdinal(string name)
    {
        var i = Array.FindIndex(_names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 ? i : throw new IndexOutOfRangeException(name);
    }

    /// <inheritdoc />
    public override string GetDataTypeName(int ordinal) => _providerTypes[ordinal];

    /// <inheritdoc />
    public override Type GetFieldType(int ordinal) => _types[ordinal];

    /// <inheritdoc />
    public override bool GetBoolean(int ordinal) => Convert.ToBoolean(Required(ordinal), CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override byte GetByte(int ordinal) => Convert.ToByte(Required(ordinal), CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length)
    {
        var bytes = (byte[])Required(ordinal);
        if (buffer is null)
        {
            return bytes.Length;
        }

        var count = (int)Math.Min(length, bytes.Length - dataOffset);
        Array.Copy(bytes, dataOffset, buffer, bufferOffset, count);
        return count;
    }

    /// <inheritdoc />
    public override char GetChar(int ordinal) => Convert.ToChar(Required(ordinal), CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length)
    {
        var text = GetString(ordinal);
        if (buffer is null)
        {
            return text.Length;
        }

        var count = (int)Math.Min(length, text.Length - dataOffset);
        text.CopyTo((int)dataOffset, buffer, bufferOffset, count);
        return count;
    }

    /// <inheritdoc />
    public override DateTime GetDateTime(int ordinal) => Convert.ToDateTime(Required(ordinal), CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override decimal GetDecimal(int ordinal) => Convert.ToDecimal(Required(ordinal), CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override double GetDouble(int ordinal) => Convert.ToDouble(Required(ordinal), CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override float GetFloat(int ordinal) => Convert.ToSingle(Required(ordinal), CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override Guid GetGuid(int ordinal) => (Guid)Required(ordinal);

    /// <inheritdoc />
    public override short GetInt16(int ordinal) => Convert.ToInt16(Required(ordinal), CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override int GetInt32(int ordinal) => Convert.ToInt32(Required(ordinal), CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override long GetInt64(int ordinal) => Convert.ToInt64(Required(ordinal), CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override string GetString(int ordinal) => Convert.ToString(Required(ordinal), CultureInfo.InvariantCulture) ?? string.Empty;

    /// <inheritdoc />
    public override IEnumerator GetEnumerator() => new DbEnumerator(this, closeReader: false);

    /// <inheritdoc />
    public override void Close() => CloseAsync().GetAwaiter().GetResult();

    /// <inheritdoc />
    public override async Task CloseAsync()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        try
        {
            // A caller that read a whole result set left only the closing frame behind. Reading it first avoids a late
            // cancel, which Db2 delivers to the next statement of the connection (SQL0952N).
            if (!_finished && _resultEnded)
            {
                var next = await Host.ReceiveAsync().ConfigureAwait(false);
                if (next[0] == Wire.Done)
                {
                    FinishFrom(next);
                }
                else if (next[0] == Wire.Fail)
                {
                    _finished = true;
                }
            }

            if (!_finished)
            {
                // Stopped before the end: the host is told to cancel and what it still sends is discarded.
                Host.RequestCancel();
                while (!_finished)
                {
                    var frame = await Host.ReceiveAsync().ConfigureAwait(false);
                    if (frame[0] is Wire.Done or Wire.Fail)
                    {
                        _finished = true;
                    }
                }
            }
        }
        catch (RemoteDbException)
        {
            // Host failure while draining: the connection will report it on the next use.
        }
        finally
        {
            Host.RequestEnded();
            await _registration.DisposeAsync().ConfigureAwait(false);
            _connection.ActiveReader = null;
        }
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await CloseAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Close();
        }

        base.Dispose(disposing);
    }

    private object? Current(int ordinal)
    {
        if (_index < 0 || _index >= _batch.Count)
        {
            throw new InvalidOperationException("There is no current row.");
        }

        return _batch[_index][ordinal];
    }

    private object Required(int ordinal) => Current(ordinal) ?? throw new InvalidCastException("The value is null.");

    private async Task BeginResultAsync(byte[] frame)
    {
        switch (frame[0])
        {
            case Wire.ResultStart:
                var r = Wire.Body(frame);
                var count = r.ReadInt32();
                _names = new string[count];
                _providerTypes = new string[count];
                _types = new Type[count];
                for (var i = 0; i < count; i++)
                {
                    _names[i] = r.ReadString();
                    _providerTypes[i] = r.ReadString();
                    _types[i] = ValueCodec.ResolveType(r.ReadString());
                }

                _batch = [];
                _index = -1;
                _resultEnded = false;
                _hasRows = false;

                // Looks ahead one frame so HasRows is true to its word and an early failure surfaces here.
                await ReceiveBatchAsync().ConfigureAwait(false);
                _hasRows = _batch.Count > 0;
                break;
            case Wire.Done:
                FinishFrom(frame);
                break;
            default:
                throw frame[0] == Wire.Fail
                    ? RemoteReply.ToException(frame)
                    : new RemoteDbException(RemoteFailureKind.Protocol, "The connector helper sent an unexpected message.");
        }
    }

    private async Task ReceiveBatchAsync()
    {
        var frame = await Host.ReceiveAsync().ConfigureAwait(false);
        switch (frame[0])
        {
            case Wire.Rows:
                var r = Wire.Body(frame);
                var rows = r.ReadInt32();
                _batch = new List<object?[]>(rows);
                _index = -1;
                for (var i = 0; i < rows; i++)
                {
                    var row = new object?[_names.Length];
                    for (var c = 0; c < row.Length; c++)
                    {
                        row[c] = ValueCodec.Read(r);
                    }

                    _batch.Add(row);
                }

                break;
            case Wire.ResultEnd:
                _resultEnded = true;
                _batch = [];
                _index = -1;
                break;
            case Wire.Done:
                FinishFrom(frame);
                break;
            default:
                _finished = true;
                Host.RequestEnded();
                throw frame[0] == Wire.Fail
                    ? RemoteReply.ToException(frame)
                    : new RemoteDbException(RemoteFailureKind.Protocol, "The connector helper sent an unexpected message.");
        }
    }

    private void FinishFrom(byte[] frame)
    {
        _affected = Wire.Body(frame).ReadInt32();
        _finished = true;
        _resultEnded = true;
        _names = [];
        _batch = [];
        _index = -1;
        Host.RequestEnded();
    }
}
