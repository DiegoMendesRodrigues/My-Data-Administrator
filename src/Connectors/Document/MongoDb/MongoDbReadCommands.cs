using MongoDB.Bson;
using MongoDB.Driver;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// The only server commands run outside the writers, from a closed list of reading commands: an architecture test keeps
/// <c>RunCommand</c> out of every other class (ADR-MDA-096).
/// </summary>
internal static class MongoDbReadCommands
{
    public static Task<BsonDocument> BuildInfoAsync(IMongoClient client, CancellationToken cancellationToken) =>
        RunAsync(client, new BsonDocument("buildInfo", 1), cancellationToken);

    public static Task<BsonDocument> UsersAsync(IMongoClient client, CancellationToken cancellationToken) =>
        RunAsync(client, new BsonDocument("usersInfo", new BsonDocument("forAllDBs", true)), cancellationToken);

    private static Task<BsonDocument> RunAsync(IMongoClient client, BsonDocument command, CancellationToken cancellationToken) =>
        client.GetDatabase("admin").RunCommandAsync<BsonDocument>(command, cancellationToken: cancellationToken);
}
