using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace MyDataAdministrator.Connectors.Isolation;

/// <summary>A command run by the driver in the helper process.</summary>
public sealed class RemoteDbCommand : DbCommand
{
    private readonly RemoteDbParameterCollection _parameters = new();
    private string _text = string.Empty;
    private RemoteDbConnection? _connection;

    /// <inheritdoc />
    [AllowNull]
    public override string CommandText
    {
        get => _text;
        set => _text = value ?? string.Empty;
    }

    /// <inheritdoc />
    public override int CommandTimeout { get; set; } = 30;

    /// <inheritdoc />
    public override CommandType CommandType
    {
        get => CommandType.Text;
        set
        {
            if (value != CommandType.Text)
            {
                throw new NotSupportedException("Only text commands cross to the connector helper.");
            }
        }
    }

    /// <inheritdoc />
    public override bool DesignTimeVisible { get; set; }

    /// <inheritdoc />
    public override UpdateRowSource UpdatedRowSource { get; set; }

    /// <inheritdoc />
    protected override DbConnection? DbConnection
    {
        get => _connection;
        set => _connection = (RemoteDbConnection?)value;
    }

    /// <inheritdoc />
    protected override DbParameterCollection DbParameterCollection => _parameters;

    /// <inheritdoc />
    protected override DbTransaction? DbTransaction { get; set; }

    /// <inheritdoc />
    public override void Cancel() => _connection?.Host.RequestCancel();

    /// <inheritdoc />
    public override void Prepare()
    {
    }

    /// <inheritdoc />
    public override int ExecuteNonQuery() => ExecuteNonQueryAsync(CancellationToken.None).GetAwaiter().GetResult();

    /// <inheritdoc />
    public override object? ExecuteScalar() => ExecuteScalarAsync(CancellationToken.None).GetAwaiter().GetResult();

    /// <inheritdoc />
    public override async Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
    {
        var done = await RunAsync(Wire.ModeNonQuery, cancellationToken).ConfigureAwait(false);
        return done.Affected;
    }

    /// <inheritdoc />
    public override async Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken)
    {
        var done = await RunAsync(Wire.ModeScalar, cancellationToken).ConfigureAwait(false);
        return done.Scalar;
    }

    /// <inheritdoc />
    protected override DbParameter CreateDbParameter() => new RemoteDbParameter();

    /// <inheritdoc />
    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
        ExecuteDbDataReaderAsync(behavior, CancellationToken.None).GetAwaiter().GetResult();

    /// <inheritdoc />
    protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
    {
        var connection = Prepare0();
        var registration = cancellationToken.Register(connection.Host.RequestCancel);
        try
        {
            await connection.Host.SendAsync(BuildExec(Wire.ModeReader)).ConfigureAwait(false);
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

    private async Task<(int Affected, object? Scalar)> RunAsync(byte mode, CancellationToken ct)
    {
        var connection = Prepare0();
        using var registration = ct.Register(connection.Host.RequestCancel);
        await connection.Host.SendAsync(BuildExec(mode)).ConfigureAwait(false);
        var reply = await connection.Host.ReceiveAsync().ConfigureAwait(false);
        connection.Host.RequestEnded();
        return RemoteReply.Expect(reply, Wire.Done, static r => (r.ReadInt32(), ValueCodec.Read(r)));
    }

    private RemoteDbConnection Prepare0()
    {
        var connection = _connection ?? throw new InvalidOperationException("The command has no connection.");
        if (connection.State != ConnectionState.Open)
        {
            throw new InvalidOperationException("The connection is not open.");
        }

        if (connection.ActiveReader is not null)
        {
            throw new InvalidOperationException("There is already an open reader on this connection.");
        }

        return connection;
    }

    private byte[] BuildExec(byte mode) => Wire.Build(Wire.Exec, w =>
    {
        w.Write(mode);
        w.Write(_text);
        w.Write(CommandTimeout);
        w.Write(_parameters.Items.Count);
        foreach (var p in _parameters.Items)
        {
            w.Write(p.ParameterName);
            w.Write(p.DbType == DbType.Object ? -1 : (int)p.DbType);
            var value = p.Value is DBNull ? null : p.Value;
            ValueCodec.Write(w, value, value is null ? typeof(string) : ValueCodec.WireType(value.GetType()));
        }
    });
}
