using System.Net;
using Microsoft.Azure.Cosmos;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>Errors of the Cosmos DB connector. Messages never carry the account key or item values.</summary>
internal static class CosmosDbErrors
{
    public static Error EndpointRequired { get; } =
        Error.Validation("cosmosdb.endpoint_required", "Enter the account address as host or host:port (for example myaccount.documents.azure.com).");

    public static Error EndpointInvalid { get; } =
        Error.Validation("cosmosdb.endpoint_invalid", "The address must be host or host:port, without a scheme and without a key.");

    public static Error KeyRequired { get; } =
        Error.Validation("cosmosdb.key_required", "Enter the account key as the password.");

    public static Error InsecureOnlyLocal { get; } =
        Error.Validation("cosmosdb.insecure_only_local", "The insecure_tls option is only accepted for localhost (the emulator).");

    public static Error SessionClosed { get; } =
        new("cosmosdb.session_closed", "The session is closed.", ErrorCategory.Provider);

    public static Error SessionMismatch { get; } =
        new("cosmosdb.session_mismatch", "The session does not belong to the Cosmos DB connector.", ErrorCategory.Provider);

    public static Error ObjectNotFound { get; } =
        Error.NotFound("cosmosdb.object_not_found", "The object does not exist.");

    public static Error OnlyReads { get; } =
        Error.Unsupported("cosmosdb.only_reads", "The Cosmos DB connector is read-only: send one SELECT statement.");

    public static Error ContainerRequired { get; } =
        Error.Validation("cosmosdb.container_required", "Name the container in the FROM clause, for example SELECT * FROM items i, and name the database in the profile.");

    public static Error DatabaseRequired { get; } =
        Error.Validation("cosmosdb.database_required", "Name the database in the profile to run queries.");

    public static Error ReadOnly { get; } =
        Error.Forbidden("cosmosdb.read_only", "The connection is read-only; nothing was written.");

    public static Error Unsupported(string what) =>
        Error.Unsupported("cosmosdb.unsupported", $"The Cosmos DB connector does not support {what}.");

    public static Error FromStatus(HttpStatusCode status, string? message) => status switch
    {
        HttpStatusCode.Unauthorized => new Error("cosmosdb.authentication_failed", "The account rejected the key.", ErrorCategory.Authentication),
        HttpStatusCode.Forbidden => new Error("cosmosdb.not_authorized", "The key is not allowed to do this.", ErrorCategory.Authorization),
        HttpStatusCode.NotFound => Error.NotFound("cosmosdb.not_found", "The database or container does not exist."),
        HttpStatusCode.BadRequest => new Error("cosmosdb.bad_request", $"The account rejected the query: {Clean(message)}", ErrorCategory.Syntax),
        HttpStatusCode.RequestTimeout => new Error("cosmosdb.timeout", "The query exceeded the time limit.", ErrorCategory.Timeout),
        HttpStatusCode.TooManyRequests => new Error("cosmosdb.throttled", "Cosmos DB throttled the request (429); try again later.", ErrorCategory.Provider),
        _ => new Error("cosmosdb.error", $"The account answered {(int)status}: {Clean(message)}", ErrorCategory.Provider),
    };

    public static Error From(Exception exception, bool cancelled)
    {
        if (cancelled || exception is OperationCanceledException and not TaskCanceledException)
        {
            return Error.Cancelled;
        }

        return exception switch
        {
            CosmosException cosmos => FromStatus(cosmos.StatusCode, cosmos.Message),
            TaskCanceledException or TimeoutException => new Error("cosmosdb.timeout", "The query exceeded the time limit.", ErrorCategory.Timeout),
            HttpRequestException => new Error("cosmosdb.unreachable", "Could not reach the Cosmos DB account (address, network or TLS).", ErrorCategory.Network),
            _ => new Error("cosmosdb.error", $"The Cosmos DB connector reported an error ({exception.GetType().Name}).", ErrorCategory.Provider),
        };
    }

    // Only the first line: the rest repeats the request.
    private static string Clean(string? text) => ErrorText.Limit(text?.TrimStart().Split('\n')[0].Trim());
}
