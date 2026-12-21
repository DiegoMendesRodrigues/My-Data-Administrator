using System.Net;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>Errors of the CouchDB connector. Messages never carry passwords or document values.</summary>
internal static class CouchDbErrors
{
    public static Error EndpointRequired { get; } =
        Error.Validation("couchdb.endpoint_required", "Enter the server address as host or host:port.");

    public static Error EndpointInvalid { get; } =
        Error.Validation("couchdb.endpoint_invalid", "The server address must be host or host:port, without http:// and without a password.");

    public static Error DatabaseRequired { get; } =
        Error.Validation("couchdb.database_required", "The command needs a database: name it in the command or in the profile.");

    public static Error SessionClosed { get; } =
        new("couchdb.session_closed", "The session is closed.", ErrorCategory.Provider);

    public static Error SessionMismatch { get; } =
        new("couchdb.session_mismatch", "The session does not belong to the CouchDB connector.", ErrorCategory.Provider);

    public static Error ObjectNotFound { get; } =
        Error.NotFound("couchdb.object_not_found", "The object does not exist or is not a database.");

    public static Error AuthenticationFailed { get; } =
        new("couchdb.authentication_failed", "The server rejected the user or password.", ErrorCategory.Authentication);

    public static Error Unsupported(string what) =>
        Error.Unsupported("couchdb.unsupported", $"The CouchDB connector is read-only and does not support {what}.");

    public static Error FromStatus(HttpStatusCode status, string? reason) => status switch
    {
        HttpStatusCode.Unauthorized => AuthenticationFailed,
        HttpStatusCode.Forbidden => new Error("couchdb.not_authorized", "The user is not allowed to read this database.", ErrorCategory.Authorization),
        HttpStatusCode.NotFound => Error.NotFound("couchdb.not_found", "The database does not exist."),
        HttpStatusCode.BadRequest => new Error("couchdb.bad_request", $"The server rejected the query: {Clean(reason)}", ErrorCategory.Syntax),
        HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => new Error("couchdb.timeout", "The command exceeded the time limit.", ErrorCategory.Timeout),
        _ => new Error("couchdb.error", $"The server answered {(int)status}: {Clean(reason)}", ErrorCategory.Provider),
    };

    public static Error From(Exception exception, bool cancelled)
    {
        if (cancelled)
        {
            return Error.Cancelled;
        }

        return exception switch
        {
            TaskCanceledException or TimeoutException => new Error("couchdb.timeout", "The command exceeded the time limit.", ErrorCategory.Timeout),
            OperationCanceledException => Error.Cancelled,
            HttpRequestException => new Error("couchdb.unreachable", "Could not reach the CouchDB server (address, network or TLS).", ErrorCategory.Network),
            System.Text.Json.JsonException => new Error("couchdb.bad_response", "The server answered something that is not JSON.", ErrorCategory.Provider),
            _ => new Error("couchdb.error", $"The CouchDB connector reported an error ({exception.GetType().Name}).", ErrorCategory.Provider),
        };
    }

    private static string Clean(string? text) => string.IsNullOrWhiteSpace(text) ? "no details" : text.Length > 300 ? text[..300] : text;
}
