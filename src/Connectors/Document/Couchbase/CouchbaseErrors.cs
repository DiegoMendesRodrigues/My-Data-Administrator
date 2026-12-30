using System.Net;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>Errors of the Couchbase connector. Messages never carry passwords or document values.</summary>
internal static class CouchbaseErrors
{
    public static Error EndpointRequired { get; } =
        Error.Validation("couchbase.endpoint_required", "Enter the server address as host or host:port.");

    public static Error EndpointInvalid { get; } =
        Error.Validation("couchbase.endpoint_invalid", "The server address must be host or host:port, without a scheme and without a password.");

    public static Error QueryPortInvalid { get; } =
        Error.Validation("couchbase.query_port_invalid", "The query_port option must be a port number.");

    public static Error SessionClosed { get; } =
        new("couchbase.session_closed", "The session is closed.", ErrorCategory.Provider);

    public static Error SessionMismatch { get; } =
        new("couchbase.session_mismatch", "The session does not belong to the Couchbase connector.", ErrorCategory.Provider);

    public static Error ObjectNotFound { get; } =
        Error.NotFound("couchbase.object_not_found", "The object does not exist.");

    public static Error OnlyReads { get; } =
        Error.Unsupported("couchbase.only_reads", "The Couchbase connector is read-only: send one SELECT statement.");

    public static Error AuthenticationFailed { get; } =
        new("couchbase.authentication_failed", "The server rejected the user or password.", ErrorCategory.Authentication);

    public static Error ReadOnly { get; } =
        Error.Forbidden("couchbase.read_only", "The connection is read-only; nothing was written.");

    public static Error Unsupported(string what) =>
        Error.Unsupported("couchbase.unsupported", $"The Couchbase connector does not support {what}.");

    public static Error FromStatus(HttpStatusCode status, string? message) => status switch
    {
        HttpStatusCode.Unauthorized => AuthenticationFailed,
        HttpStatusCode.Forbidden => new Error("couchbase.not_authorized", "The user is not allowed to do this.", ErrorCategory.Authorization),
        HttpStatusCode.NotFound => Error.NotFound("couchbase.not_found", "The bucket, scope or collection does not exist."),
        HttpStatusCode.BadRequest => new Error("couchbase.bad_request", $"The server rejected the query: {ErrorText.Limit(message)}", ErrorCategory.Syntax),
        HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => new Error("couchbase.timeout", "The query exceeded the time limit.", ErrorCategory.Timeout),
        _ => new Error("couchbase.error", $"The server answered {(int)status}: {ErrorText.Limit(message)}", ErrorCategory.Provider),
    };

    public static Error From(Exception exception, bool cancelled)
    {
        if (cancelled)
        {
            return Error.Cancelled;
        }

        return exception switch
        {
            TaskCanceledException or TimeoutException => new Error("couchbase.timeout", "The query exceeded the time limit.", ErrorCategory.Timeout),
            OperationCanceledException => Error.Cancelled,
            HttpRequestException => new Error("couchbase.unreachable", "Could not reach the Couchbase server (address, network or TLS).", ErrorCategory.Network),
            System.Text.Json.JsonException => new Error("couchbase.bad_response", "The server answered something that is not JSON.", ErrorCategory.Provider),
            _ => new Error("couchbase.error", $"The Couchbase connector reported an error ({exception.GetType().Name}).", ErrorCategory.Provider),
        };
    }
}
