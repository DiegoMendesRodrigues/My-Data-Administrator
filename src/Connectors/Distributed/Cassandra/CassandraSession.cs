using Cassandra;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>One cluster connection. The driver is asynchronous and thread-safe; there are no transactions in this read-only connector.</summary>
internal sealed class CassandraSession(ICluster cluster, ISession session, string? keyspace, bool readOnly, SessionDescriptor descriptor)
    : ReadOnlyDatabaseSession(descriptor, readOnly, CassandraErrors.Unsupported)
{
    public ICluster Cluster => cluster;

    public ISession Driver => session;

    /// <summary>User of the profile; null without authentication.</summary>
    public string? UserName { get; init; }

    /// <summary>Keyspace of the profile; null when the profile names none.</summary>
    public string? Keyspace => keyspace;

    protected override async ValueTask CloseAsync() => await cluster.ShutdownAsync().ConfigureAwait(false);
}
