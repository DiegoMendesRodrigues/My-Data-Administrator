using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Connections;
using StackExchange.Redis;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>One multiplexer. The driver is asynchronous and thread-safe; there are no explicit transactions.</summary>
internal sealed class RedisSession(IConnectionMultiplexer multiplexer, int? database, bool readOnly, SessionDescriptor descriptor)
    : ReadOnlyDatabaseSession(descriptor, readOnly, RedisErrors.Unsupported)
{
    public override bool IsOpen => base.IsOpen && multiplexer.IsConnected;

    public IConnectionMultiplexer Multiplexer => multiplexer;

    /// <summary>Database of the profile; null when the profile names none.</summary>
    public int? Database => database;

    protected override ValueTask CloseAsync() => multiplexer.DisposeAsync();
}
