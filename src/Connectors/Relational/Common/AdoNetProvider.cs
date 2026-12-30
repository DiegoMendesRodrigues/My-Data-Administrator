using System.Data;
using System.Data.Common;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>
/// Driver-specific behaviour of an ADO.NET connector: error mapping, parameter names, isolation
/// levels and value reading. One instance per connector; it identifies the sessions it opened.
/// </summary>
public abstract class AdoNetProvider
{
    /// <summary>Rows materialized per result set (one more than a full page reveals that there are more).</summary>
    public const int MaxBufferedRowsPerSet = 10_001;

    /// <summary>Result sets kept per command; later ones are skipped.</summary>
    public const int MaxResultSets = 100;

    /// <summary>Command timeout when the request sets none.</summary>
    public const int DefaultTimeoutSeconds = 30;

    /// <summary>Creates the provider.</summary>
    /// <param name="errorPrefix">Prefix of error codes, usually the connector ID.</param>
    /// <param name="displayName">Product name used in messages.</param>
    protected AdoNetProvider(string errorPrefix, string displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorPrefix);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ErrorPrefix = errorPrefix;
        DisplayName = displayName;
        SessionMismatch = Error.Validation($"{errorPrefix}.session_mismatch", $"The session was not opened by the {displayName} connector.");
        SessionClosed = Error.Validation($"{errorPrefix}.session_closed", "The session is closed.");
        ConnectionLostInTransaction = Error.Conflict(
            $"{errorPrefix}.connection_lost_in_transaction", "The connection dropped and the server rolled the transaction back.");
        NoTransaction = Error.Validation($"{errorPrefix}.no_transaction", "There is no open transaction.");
        TransactionOpen = Error.Conflict($"{errorPrefix}.transaction_open", "A transaction is already open in this session.");
        ObjectNotFound = Error.NotFound($"{errorPrefix}.object_not_found", "The database object was not found.");
        EndpointRequired = Error.Validation($"{errorPrefix}.endpoint_required", "Enter the server address (host or host:port).");
        InvalidContinuation = Error.Validation($"{errorPrefix}.invalid_continuation", "The continuation token is not valid.");
    }

    /// <summary>Prefix of error codes.</summary>
    public string ErrorPrefix { get; }

    /// <summary>Product name used in messages.</summary>
    public string DisplayName { get; }

    /// <summary>The session belongs to another connector.</summary>
    public Error SessionMismatch { get; }

    /// <summary>The session was closed.</summary>
    public Error SessionClosed { get; }

    /// <summary>The connection dropped with a transaction open.</summary>
    public Error ConnectionLostInTransaction { get; }

    /// <summary>Cheapest statement the server answers, used to check an idle connection.</summary>
    public virtual string PingCommandText => "SELECT 1";

    /// <summary>Commit or rollback without a transaction.</summary>
    public Error NoTransaction { get; }

    /// <summary>A transaction is already open.</summary>
    public Error TransactionOpen { get; }

    /// <summary>The object ID does not resolve to an object.</summary>
    public Error ObjectNotFound { get; }

    /// <summary>The profile has no endpoint.</summary>
    public Error EndpointRequired { get; }

    /// <summary>The metadata continuation token cannot be parsed.</summary>
    public Error InvalidContinuation { get; }

    /// <summary>Endpoint that cannot be parsed.</summary>
    public Error InvalidEndpoint(string endpoint) =>
        Error.Validation($"{ErrorPrefix}.invalid_endpoint", $"'{endpoint}' is not a valid address. Use host or host:port.");

    /// <summary>Isolation level the server does not offer.</summary>
    public Error IsolationUnsupported(string level) =>
        Error.Unsupported($"{ErrorPrefix}.isolation_unsupported", $"{DisplayName} does not support the isolation level '{level}'.");

    /// <summary>Object kind without a create script.</summary>
    public Error ScriptUnsupported(string kind) =>
        Error.Unsupported($"{ErrorPrefix}.script_unsupported", $"{DisplayName} has no create script for objects of kind {kind}.");

    /// <summary>The connection broke while an operation ran; the session opens another for the next one.</summary>
    /// <param name="reason">What the driver said. Must not include connection secrets.</param>
    public Error ConnectionLost(string reason) =>
        new($"{ErrorPrefix}.connection_lost", $"The connection to the {DisplayName} server was lost: {reason}", ErrorCategory.Network, IsTransient: true);

    /// <summary>The server could not be reached.</summary>
    public Error Unreachable(string message) =>
        new($"{ErrorPrefix}.unreachable", message, ErrorCategory.Network, IsTransient: true);

    /// <summary>
    /// Whether cancelling a statement aborts the enclosing transaction (PostgreSQL). When true, a
    /// truncated result inside a transaction is drained instead of cancelled.
    /// </summary>
    public virtual bool CancelAbortsTransaction => true;

    /// <summary>
    /// Whether the driver ignores the token of <c>ExecuteReaderAsync</c> while the statement runs, so the executor must call
    /// <see cref="DbCommand.Cancel"/> itself when the token fires (ODP.NET).
    /// </summary>
    public virtual bool CancelWithCommand => false;

    /// <summary>Converts a driver exception into an error. Must never include connection secrets.</summary>
    public abstract Error MapException(DbException exception);

    /// <summary>Converts a non-driver exception raised by the driver (socket, TLS...), or returns null to rethrow.</summary>
    public virtual Error? MapOtherException(Exception exception) => exception switch
    {
        TimeoutException => new Error($"{ErrorPrefix}.timeout", "The operation timed out.", ErrorCategory.Timeout, IsTransient: true),
        System.Net.Sockets.SocketException or IOException => Unreachable($"Could not reach the {DisplayName} server: {exception.Message}"),
        System.Security.Authentication.AuthenticationException =>
            new Error($"{ErrorPrefix}.tls_failed", $"The TLS handshake failed: {exception.Message}", ErrorCategory.Network),
        _ => null,
    };

    /// <summary>The value to bind for a parameter; a driver that cannot take a type as it is converts it here (never concatenated into SQL).</summary>
    public virtual object? NormalizeParameter(object? value) => value;

    /// <summary>Lets a driver adjust the parameters once they are all bound. Never changes the text or the values.</summary>
    public virtual void ConfigureBoundCommand(DbCommand command)
    {
    }

    /// <summary>Lets a driver configure a command before it runs (for example bind by name). Never changes the text or the values.</summary>
    public virtual void ConfigureCommand(DbCommand command)
    {
    }

    /// <summary>Lets a driver type a bound parameter that it would infer badly (long text, binary, fractions of seconds).</summary>
    public virtual void ConfigureParameter(DbParameter parameter, object? value)
    {
    }

    /// <summary>The text the driver receives for a statement; a driver that refuses a trailing terminator removes it here.</summary>
    public virtual string PrepareCommandText(string text) => text;

    /// <summary>The name a parameter has in the command text.</summary>
    public virtual string ParameterName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Length > 0 && name[0] is '@' or ':' or '$' ? name : "@" + name;
    }

    /// <summary>Maps a requested isolation level; null or empty selects the server default.</summary>
    public virtual Result<IsolationLevel> ParseIsolationLevel(string? level) =>
        level?.Trim().ToUpperInvariant() switch
        {
            null or "" => IsolationLevel.Unspecified,
            "READ UNCOMMITTED" => IsolationLevel.ReadUncommitted,
            "READ COMMITTED" => IsolationLevel.ReadCommitted,
            "REPEATABLE READ" => IsolationLevel.RepeatableRead,
            "SERIALIZABLE" => IsolationLevel.Serializable,
            _ => IsolationUnsupported(level!),
        };

    /// <summary>
    /// The CLR type of a column. A driver may have none for a type it does not convert (an extension type in Npgsql) and throws:
    /// the column is then <see cref="object"/>, and <see cref="ReadValue"/> decides what a cell shows.
    /// </summary>
    public virtual Type FieldType(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        try
        {
            return reader.GetFieldType(ordinal);
        }
        catch (Exception ex) when (ex is InvalidCastException or NotSupportedException)
        {
            return typeof(object);
        }
    }

    /// <summary>A cell of a read in streaming (export, transfer, comparison): always the whole value.</summary>
    public virtual object? ReadStreamValue(DbDataReader reader, int ordinal) => ReadValue(reader, ordinal);

    /// <summary>
    /// Reads a cell. Values the driver cannot convert to a CLR type become a placeholder instead
    /// of failing the whole result.
    /// </summary>
    public virtual object? ReadValue(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        try
        {
            if (reader.IsDBNull(ordinal))
            {
                return null;
            }

            var value = reader.GetValue(ordinal);
            return value is Array array and not byte[]? FormatArray(array) : value;
        }
        catch (Exception ex) when (ex is InvalidCastException or NotSupportedException or OverflowException)
        {
            return $"<{reader.GetDataTypeName(ordinal)}>";
        }
    }

    private static string FormatArray(Array array)
    {
        var items = new List<string>(array.Length);
        foreach (var item in array)
        {
            items.Add(item switch
            {
                null or DBNull => "NULL",
                IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
                _ => item.ToString() ?? string.Empty,
            });
        }

        return "{" + string.Join(",", items) + "}";
    }
}
