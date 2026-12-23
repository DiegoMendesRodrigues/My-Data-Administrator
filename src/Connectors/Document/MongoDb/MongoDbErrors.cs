using MongoDB.Driver;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>Errors of the MongoDB connector. Messages never carry connection strings, credentials or documents.</summary>
internal static class MongoDbErrors
{
    public static Error EndpointRequired { get; } =
        Error.Validation("mongodb.endpoint_required", "Enter the server address (host:port) or a mongodb:// address without credentials.");

    public static Error CredentialsInEndpoint { get; } =
        Error.Validation("mongodb.credentials_in_endpoint", "Do not put the user or password in the address: use the user and password fields, so the password goes to the secret store.");

    public static Error EndpointInvalid { get; } =
        Error.Validation("mongodb.endpoint_invalid", "The server address is not valid.");

    public static Error DatabaseRequired { get; } =
        Error.Validation("mongodb.database_required", "The command needs a database: fill the database of the connection or name it in the command.");

    public static Error SessionClosed { get; } =
        new("mongodb.session_closed", "The session is closed.", ErrorCategory.Provider);

    public static Error SessionMismatch { get; } =
        new("mongodb.session_mismatch", "The session does not belong to the MongoDB connector.", ErrorCategory.Provider);

    public static Error Unsupported(string what) =>
        Error.Unsupported("mongodb.unsupported", $"The MongoDB connector is read-only and does not support {what}.");

    public static Error ObjectNotFound { get; } =
        Error.NotFound("mongodb.object_not_found", "The object does not exist or is not a database or collection.");

    public static Error From(Exception exception, bool cancelled)
    {
        if (cancelled || exception is OperationCanceledException)
        {
            return Error.Cancelled;
        }

        return exception switch
        {
            MongoAuthenticationException => new Error("mongodb.authentication_failed", "The server rejected the user or password.", ErrorCategory.Authentication),
            MongoCommandException { Code: 13 or 18 } => new Error("mongodb.not_authorized", "The user is not authorized to do this.", ErrorCategory.Authorization),
            MongoExecutionTimeoutException => new Error("mongodb.timeout", "The command exceeded the time limit.", ErrorCategory.Timeout),
            TimeoutException or MongoConnectionException => new Error("mongodb.unreachable", "Could not reach the MongoDB server (address, network, TLS or timeout). On MongoDB Atlas, check that your IP address is allowed in Network Access.", ErrorCategory.Network),
            FormatException or MongoCommandException { Code: 2 or 4 or 9 } => new Error("mongodb.command_rejected", "The server rejected the command (check the filter, projection and sort).", ErrorCategory.Syntax),
            MongoException => new Error("mongodb.error", $"The MongoDB server reported an error ({exception.GetType().Name}).", ErrorCategory.Provider),
            _ => new Error("mongodb.error", $"The MongoDB driver reported an error ({exception.GetType().Name}).", ErrorCategory.Provider),
        };
    }
}
