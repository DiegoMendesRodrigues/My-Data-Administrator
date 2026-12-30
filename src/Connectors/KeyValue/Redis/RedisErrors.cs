using MyDataAdministrator.BuildingBlocks;
using StackExchange.Redis;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>Errors of the Redis connector. Messages never carry passwords, keys or values.</summary>
internal static class RedisErrors
{
    public static Error EndpointRequired { get; } =
        Error.Validation("redis.endpoint_required", "Enter the server address as host or host:port.");

    public static Error EndpointInvalid { get; } =
        Error.Validation("redis.endpoint_invalid", "The server address must be host or host:port, without redis:// and without a password.");

    public static Error DatabaseInvalid { get; } =
        Error.Validation("redis.database_invalid", "The database must be a number from 0 to 255.");

    public static Error SessionClosed { get; } =
        new("redis.session_closed", "The session is closed.", ErrorCategory.Provider);

    public static Error SessionMismatch { get; } =
        new("redis.session_mismatch", "The session does not belong to the Redis connector.", ErrorCategory.Provider);

    public static Error KeyNotFound { get; } =
        Error.NotFound("redis.key_not_found", "The key does not exist.");

    public static Error ObjectNotFound { get; } =
        Error.NotFound("redis.object_not_found", "The object does not exist or is not a database.");

    public static Error ReadOnly { get; } =
        Error.Forbidden("redis.read_only", "The connection is read-only; nothing was written.");

    public static Error KeepTtlUnavailable { get; } =
        Error.Unsupported("redis.keep_ttl_unavailable", "This server (before Redis 6) cannot change the text without removing the expiry. Remove the expiry first.");

    public static Error Unsupported(string what) =>
        Error.Unsupported("redis.unsupported", $"The Redis connector does not support {what}.");

    public static Error From(Exception exception, bool cancelled)
    {
        if (cancelled || exception is OperationCanceledException)
        {
            return Error.Cancelled;
        }

        var message = exception.Message;
        return exception switch
        {
            RedisServerException when Has(message, "WRONGPASS") || Has(message, "NOAUTH") || Has(message, "invalid password") || Has(message, "AUTH")
                => new Error("redis.authentication_failed", "The server rejected the user or password.", ErrorCategory.Authentication),
            RedisServerException when Has(message, "NOPERM")
                => new Error("redis.not_authorized", "The user is not allowed to run this command.", ErrorCategory.Authorization),
            RedisCommandException => new Error("redis.command_rejected", $"The driver refused the command: {message}", ErrorCategory.Provider),
            RedisTimeoutException or TimeoutException => new Error("redis.timeout", "The command exceeded the time limit.", ErrorCategory.Timeout),
            RedisConnectionException => new Error("redis.unreachable", "Could not reach the Redis server (address, network, TLS or password).", ErrorCategory.Network),
            _ => new Error("redis.error", $"The Redis driver reported an error ({exception.GetType().Name}).", ErrorCategory.Provider),
        };
    }

    private static bool Has(string message, string text) => message.Contains(text, StringComparison.OrdinalIgnoreCase);

    public static Error StreamFieldsInvalid { get; } =
        Error.Validation("redis.stream_fields_invalid", "Write the entry as a JSON object of text values, such as {\"field\": \"value\"}.");
}
