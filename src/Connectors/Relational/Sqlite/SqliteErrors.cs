using Microsoft.Data.Sqlite;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Sqlite;

internal static class SqliteErrors
{
    // Primary result codes (https://sqlite.org/rescode.html).
    private const int SqliteError = 1;
    private const int SqliteBusy = 5;
    private const int SqliteLocked = 6;
    private const int SqliteReadOnly = 8;
    private const int SqliteInterrupt = 9;
    private const int SqliteCantOpen = 14;
    private const int SqliteConstraint = 19;
    private const int SqliteAuth = 23;
    private const int SqliteNotADb = 26;

    public static Error EndpointRequired { get; } =
        Error.Validation("sqlite.endpoint_required", "Enter the path of the SQLite database file.");

    public static Error UriEndpointRejected { get; } =
        Error.Validation("sqlite.uri_not_supported", "Enter a file path; SQLite URI file names are not accepted.");

    public static Error SessionMismatch { get; } =
        Error.Validation("sqlite.session_mismatch", "The session was not opened by the SQLite connector.");

    public static Error SessionClosed { get; } =
        Error.Validation("sqlite.session_closed", "The session is closed.");

    public static Error NoTransaction { get; } =
        Error.Validation("sqlite.no_transaction", "There is no open transaction.");

    public static Error TransactionOpen { get; } =
        Error.Conflict("sqlite.transaction_open", "A transaction is already open in this session.");

    public static Error ObjectNotFound { get; } =
        Error.NotFound("sqlite.object_not_found", "The database object was not found.");

    public static Error FileNotFound(string path) =>
        Error.NotFound("sqlite.file_not_found", $"The database file '{path}' does not exist.");

    public static Error UnsupportedObject(string kind) =>
        Error.Unsupported("sqlite.script_unsupported", $"SQLite does not keep a create script for objects of kind {kind}.");

    public static Error IsolationUnsupported(string level) =>
        Error.Unsupported("sqlite.isolation_unsupported", $"SQLite does not support the isolation level '{level}'.");

    /// <summary>Maps a driver exception. SQLite messages hold no credentials (there are none).</summary>
    public static Error From(SqliteException exception, bool cancelled)
    {
        if (cancelled || exception.SqliteErrorCode == SqliteInterrupt)
        {
            return Error.Cancelled;
        }

        var message = exception.Message;
        return exception.SqliteErrorCode switch
        {
            SqliteError when message.Contains("syntax error", StringComparison.OrdinalIgnoreCase) =>
                new Error("sqlite.syntax", message, ErrorCategory.Syntax),
            SqliteBusy or SqliteLocked => new Error("sqlite.busy", message, ErrorCategory.Provider, IsTransient: true),
            SqliteReadOnly => Error.Forbidden("sqlite.read_only", message),
            SqliteCantOpen => new Error("sqlite.cannot_open", message, ErrorCategory.NotFound),
            SqliteConstraint => new Error("sqlite.constraint", message, ErrorCategory.Constraint),
            SqliteAuth => Error.Forbidden("sqlite.auth", message),
            SqliteNotADb => Error.Validation("sqlite.not_a_database", message),
            _ => new Error("sqlite.error", message, ErrorCategory.Provider),
        };
    }
}
