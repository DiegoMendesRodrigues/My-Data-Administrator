using Amazon.DynamoDBv2;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>One DynamoDB client (HTTP, stateless). There are no transactions in this read-only connector.</summary>
internal sealed class DynamoDbSession(IAmazonDynamoDB client, SessionDescriptor descriptor)
    : ReadOnlyDatabaseSession(descriptor, DynamoDbErrors.Unsupported)
{
    public IAmazonDynamoDB Client => client;

    protected override ValueTask CloseAsync()
    {
        client.Dispose();
        return ValueTask.CompletedTask;
    }
}
