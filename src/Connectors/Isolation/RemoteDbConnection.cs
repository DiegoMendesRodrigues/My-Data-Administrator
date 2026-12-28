using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace MyDataAdministrator.Connectors.Isolation;

/// <summary>
/// An ADO.NET connection whose driver runs in the helper process (ADR-MDA-039). The connector code above it is the
/// same as for an in-process driver; only the native library is on the other side of the channel.
/// </summary>
public sealed class RemoteDbConnection(HostLaunchOptions launch, string providerId) : DbConnection
{
    private HostProcess? _host;
    private string _connectionString = string.Empty;
    private string _serverVersion = string.Empty;
    private ConnectionState _state = ConnectionState.Closed;

    /// <summary>The connection string for the driver. It holds the password and is sent only through the channel: never log it.</summary>
    [AllowNull]
    public override string ConnectionString
    {
        get => _connectionString;
        set => _connectionString = value ?? string.Empty;
    }

    /// <inheritdoc />
    public override string Database => string.Empty;

    /// <inheritdoc />
    public override string DataSource => string.Empty;

    /// <inheritdoc />
    public override string ServerVersion => _serverVersion;

    /// <inheritdoc />
    public override ConnectionState State => _state;

    /// <summary>The id of the helper process, for diagnostics and tests.</summary>
    public int? HostProcessId => _host?.Pid;

    internal HostProcess Host => _host ?? throw new InvalidOperationException("The connection is not open.");

    internal RemoteDbDataReader? ActiveReader { get; set; }

    /// <inheritdoc />
    public override void Open() => OpenAsync(CancellationToken.None).GetAwaiter().GetResult();

    /// <inheritdoc />
    public override async Task OpenAsync(CancellationToken cancellationToken)
    {
        if (_state == ConnectionState.Open)
        {
            return;
        }

        _state = ConnectionState.Connecting;
        try
        {
            _host = await HostProcess.StartAsync(launch, cancellationToken).ConfigureAwait(false);
            using var registration = cancellationToken.Register(() => _host.RequestCancel());
            await _host.SendAsync(Wire.Build(Wire.Open, w => { w.Write(providerId); w.Write(_connectionString); })).ConfigureAwait(false);
            var reply = await _host.ReceiveAsync().ConfigureAwait(false);
            _host.RequestEnded();
            _serverVersion = RemoteReply.Expect(reply, Wire.Ok, static r => r.ReadString());
            _state = ConnectionState.Open;
        }
        catch
        {
            _state = ConnectionState.Closed;
            if (_host is not null)
            {
                await _host.DisposeAsync().ConfigureAwait(false);
                _host = null;
            }

            throw;
        }
    }

    /// <inheritdoc />
    public override void Close() => CloseAsync().GetAwaiter().GetResult();

    /// <inheritdoc />
    public override async Task CloseAsync()
    {
        var host = _host;
        _host = null;
        _state = ConnectionState.Closed;
        if (host is null)
        {
            return;
        }

        try
        {
            if (!host.HasExited)
            {
                await host.SendAsync(Wire.Build(Wire.Close)).ConfigureAwait(false);
                await host.ReceiveAsync().ConfigureAwait(false);
            }
        }
        catch (RemoteDbException)
        {
            // The host is already gone or was killed: closing is what we wanted.
        }
        finally
        {
            await host.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await CloseAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();

    /// <summary>Most rows of a schema collection that are read.</summary>
    public const int MaxSchemaRows = 50_000;

    /// <inheritdoc />
    public override Task<DataTable> GetSchemaAsync(string collectionName, CancellationToken cancellationToken = default) =>
        GetSchemaAsync(collectionName, [], cancellationToken);

    /// <inheritdoc />
    public override async Task<DataTable> GetSchemaAsync(string collectionName, string?[] restrictionValues, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionName);
        ArgumentNullException.ThrowIfNull(restrictionValues);
        if (_state != ConnectionState.Open || ActiveReader is not null)
        {
            throw new InvalidOperationException("The connection is not free to read the schema.");
        }

        var request = Wire.Build(Wire.Schema, w =>
        {
            w.Write(collectionName);
            w.Write(restrictionValues.Length);
            foreach (var value in restrictionValues)
            {
                w.Write(value is not null);
                if (value is not null)
                {
                    w.Write(value);
                }
            }
        });

        var table = new DataTable(collectionName) { Locale = System.Globalization.CultureInfo.InvariantCulture };
        await using var reader = await RemoteDbDataReader.SendAsync(this, request, cancellationToken).ConfigureAwait(false);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            table.Columns.Add(reader.GetName(i), typeof(object));
        }

        while (table.Rows.Count < MaxSchemaRows && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var values = new object[reader.FieldCount];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = reader.IsDBNull(i) ? DBNull.Value : reader.GetValue(i);
            }

            table.Rows.Add(values);
        }

        return table;
    }

    /// <inheritdoc />
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
        BeginDbTransactionAsync(isolationLevel, CancellationToken.None).AsTask().GetAwaiter().GetResult();

    /// <inheritdoc />
    protected override async ValueTask<DbTransaction> BeginDbTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken)
    {
        await RemoteReply.RunAsync(Host, Wire.Build(Wire.Begin, w => w.Write(isolationLevel == IsolationLevel.Unspecified ? -1 : (int)isolationLevel)), cancellationToken).ConfigureAwait(false);
        return new RemoteDbTransaction(this, isolationLevel);
    }

    /// <inheritdoc />
    protected override DbCommand CreateDbCommand() => new RemoteDbCommand { Connection = this };
}

/// <summary>Reading and interpreting the replies of the host.</summary>
internal static class RemoteReply
{
    /// <summary>Sends a request that answers with a plain <c>Ok</c> and waits for it.</summary>
    public static async Task RunAsync(HostProcess host, byte[] request, CancellationToken ct)
    {
        using var registration = ct.Register(host.RequestCancel);
        await host.SendAsync(request).ConfigureAwait(false);
        var reply = await host.ReceiveAsync().ConfigureAwait(false);
        host.RequestEnded();
        Expect(reply, Wire.Ok, static _ => 0);
    }

    /// <summary>Returns the body of the expected frame; a <c>Fail</c> becomes an exception.</summary>
    public static T Expect<T>(byte[] frame, byte kind, Func<BinaryReader, T> read)
    {
        if (frame[0] == kind)
        {
            return read(Wire.Body(frame));
        }

        throw frame[0] == Wire.Fail ? ToException(frame) : new RemoteDbException(RemoteFailureKind.Protocol, "The connector helper sent an unexpected message.");
    }

    public static Exception ToException(byte[] fail)
    {
        var r = Wire.Body(fail);
        var kind = r.ReadByte();
        var sqlState = r.ReadString();
        var nativeCode = r.ReadInt32();
        var message = r.ReadString();
        return kind switch
        {
            1 => new OperationCanceledException(message),
            3 => new RemoteDbException(RemoteFailureKind.ClientLibraryMissing, message),
            2 => new RemoteDbException(RemoteFailureKind.Protocol, message),
            _ => new RemoteDbException(RemoteFailureKind.Driver, message, sqlState.Length == 0 ? null : sqlState, nativeCode),
        };
    }
}
