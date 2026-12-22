using System.Data;
using System.Data.Common;

namespace MyDataAdministrator.Connectors.Isolation;

/// <summary>A transaction of the remote connection (one at a time, like the drivers the connectors use).</summary>
internal sealed class RemoteDbTransaction(RemoteDbConnection connection, IsolationLevel isolation) : DbTransaction
{
    private bool _done;

    protected override DbConnection DbConnection => connection;

    public override IsolationLevel IsolationLevel => isolation;

    public override void Commit() => CommitAsync(CancellationToken.None).GetAwaiter().GetResult();

    public override void Rollback() => RollbackAsync(CancellationToken.None).GetAwaiter().GetResult();

    public override async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        _done = true;
        await RemoteReply.RunAsync(connection.Host, Wire.Build(Wire.Commit), cancellationToken).ConfigureAwait(false);
    }

    public override async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        _done = true;
        await RemoteReply.RunAsync(connection.Host, Wire.Build(Wire.Rollback), cancellationToken).ConfigureAwait(false);
    }

    public override async ValueTask DisposeAsync()
    {
        if (!_done && connection.State == ConnectionState.Open)
        {
            try
            {
                await RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (RemoteDbException)
            {
                // The host is gone: there is nothing left to roll back.
            }
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }
}
