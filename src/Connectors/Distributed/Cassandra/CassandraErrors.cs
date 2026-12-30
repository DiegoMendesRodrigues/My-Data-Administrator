using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>Errors of the Cassandra connector. Messages never carry passwords or row values.</summary>
internal static class CassandraErrors
{
    public static Error EndpointRequired { get; } =
        Error.Validation("cassandra.endpoint_required", "Enter the contact point as host or host:port.");

    public static Error EndpointInvalid { get; } =
        Error.Validation("cassandra.endpoint_invalid", "The contact point must be host or host:port, without a scheme and without a password.");

    public static Error KeyspaceInvalid { get; } =
        Error.Validation("cassandra.keyspace_invalid", "The keyspace name is not valid.");

    public static Error SessionClosed { get; } =
        new("cassandra.session_closed", "The session is closed.", ErrorCategory.Provider);

    public static Error SessionMismatch { get; } =
        new("cassandra.session_mismatch", "The session does not belong to the Cassandra connector.", ErrorCategory.Provider);

    public static Error ObjectNotFound { get; } =
        Error.NotFound("cassandra.object_not_found", "The object does not exist.");

    public static Error OnlyReads { get; } =
        Error.Unsupported("cassandra.only_reads", "The Cassandra connector is read-only: send one SELECT statement.");

    public static Error ReadOnly { get; } =
        Error.Forbidden("cassandra.read_only", "The connection is read-only; nothing was written.");

    public static Error Unsupported(string what) =>
        Error.Unsupported("cassandra.unsupported", $"The Cassandra connector does not support {what}.");

    public static Error From(Exception exception, bool cancelled)
    {
        if (cancelled || exception is OperationCanceledException)
        {
            return Error.Cancelled;
        }

        var message = exception.Message;
        return exception.GetType().Name switch
        {
            "NoHostAvailableException" when message.Contains("uthentic", StringComparison.OrdinalIgnoreCase) || message.Contains("credentials", StringComparison.OrdinalIgnoreCase)
                => new Error("cassandra.authentication_failed", "The server rejected the user or password.", ErrorCategory.Authentication),
            "AuthenticationException"
                => new Error("cassandra.authentication_failed", "The server rejected the user or password.", ErrorCategory.Authentication),
            "NoHostAvailableException"
                => new Error("cassandra.unreachable", "Could not reach the Cassandra node (address, network, TLS or credentials).", ErrorCategory.Network),
            "UnauthorizedException"
                => new Error("cassandra.not_authorized", "The user is not allowed to run this query.", ErrorCategory.Authorization),
            "SyntaxError"
                => new Error("cassandra.syntax", $"The CQL is not valid: {ErrorText.Limit(message)}", ErrorCategory.Syntax),
            "InvalidQueryException"
                => new Error("cassandra.invalid_query", $"The server rejected the query: {ErrorText.Limit(message)}", ErrorCategory.Validation),
            "ReadTimeoutException" or "OperationTimedOutException"
                => new Error("cassandra.timeout", "The query exceeded the time limit.", ErrorCategory.Timeout),
            "UnavailableException" or "ReadFailureException"
                => new Error("cassandra.unavailable", "Not enough replicas answered the query.", ErrorCategory.Network),
            _ => new Error("cassandra.error", $"The Cassandra driver reported an error ({exception.GetType().Name}).", ErrorCategory.Provider),
        };
    }
}
