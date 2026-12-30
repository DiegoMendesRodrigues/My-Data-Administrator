using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>Errors of the DynamoDB connector. Messages never carry keys or item values.</summary>
internal static class DynamoDbErrors
{
    public static Error EndpointRequired { get; } =
        Error.Validation("dynamodb.endpoint_required", "Enter the AWS region (for example sa-east-1) or, for DynamoDB Local, host:port.");

    public static Error EndpointInvalid { get; } =
        Error.Validation("dynamodb.endpoint_invalid", "The address must be an AWS region name or host:port, without a scheme and without a password.");

    public static Error KeyIncomplete { get; } =
        Error.Validation("dynamodb.key_incomplete", "Enter the access key ID as user and the secret access key as password, or leave both empty to use the credentials of the environment.");

    public static Error SessionClosed { get; } =
        new("dynamodb.session_closed", "The session is closed.", ErrorCategory.Provider);

    public static Error SessionMismatch { get; } =
        new("dynamodb.session_mismatch", "The session does not belong to the DynamoDB connector.", ErrorCategory.Provider);

    public static Error ObjectNotFound { get; } =
        Error.NotFound("dynamodb.object_not_found", "The object does not exist.");

    public static Error OnlyReads { get; } =
        Error.Unsupported("dynamodb.only_reads", "The DynamoDB connector is read-only: send one PartiQL SELECT statement.");

    public static Error ReadOnly { get; } =
        Error.Forbidden("dynamodb.read_only", "The connection is read-only; nothing was written.");

    public static Error Unsupported(string what) =>
        Error.Unsupported("dynamodb.unsupported", $"The DynamoDB connector does not support {what}.");

    public static Error From(Exception exception, bool cancelled)
    {
        if (cancelled || exception is OperationCanceledException)
        {
            return Error.Cancelled;
        }

        return exception.GetType().Name switch
        {
            "AmazonServiceException" or "AmazonDynamoDBException" when exception.Message.Contains("security token", StringComparison.OrdinalIgnoreCase)
                || exception.Message.Contains("signature", StringComparison.OrdinalIgnoreCase)
                => new Error("dynamodb.authentication_failed", "AWS rejected the access key or the secret.", ErrorCategory.Authentication),
            "ResourceNotFoundException" => Error.NotFound("dynamodb.not_found", "The table or index does not exist."),
            "AmazonDynamoDBException" when exception.Message.Contains("not authorized", StringComparison.OrdinalIgnoreCase)
                => new Error("dynamodb.not_authorized", "The credentials are not allowed to do this.", ErrorCategory.Authorization),
            "AmazonClientException" or "HttpRequestException"
                => new Error("dynamodb.unreachable", "Could not reach DynamoDB (region, address, network or credentials).", ErrorCategory.Network),
            "ProvisionedThroughputExceededException" or "RequestLimitExceededException"
                => new Error("dynamodb.throttled", "DynamoDB throttled the request; try again later.", ErrorCategory.Provider),
            "TimeoutException" or "TaskCanceledException"
                => new Error("dynamodb.timeout", "The query exceeded the time limit.", ErrorCategory.Timeout),
            "AmazonDynamoDBException"
                => new Error("dynamodb.rejected", $"DynamoDB rejected the request: {ErrorText.Limit(exception.Message)}", ErrorCategory.Syntax),
            _ => new Error("dynamodb.error", $"The DynamoDB connector reported an error ({exception.GetType().Name}).", ErrorCategory.Provider),
        };
    }
}
