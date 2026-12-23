using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Common;

/// <summary>How a use case ends the transaction it opened, the same way everywhere.</summary>
internal static class SessionTransactions
{
    /// <summary>Code of a commit whose answer never came: nobody knows whether the data stayed.</summary>
    public const string CommitUnknown = "transaction.commit_unknown";

    /// <summary>
    /// Commits. The user can give up until the command is sent, never after: cancelling a commit only hides its result. A failure
    /// comes back with the transaction already undone, or as <see cref="CommitUnknown"/> when the answer was lost on the way.
    /// </summary>
    /// <exception cref="OperationCanceledException">The user gave up before the commit; the caller still has to roll back.</exception>
    public static async Task<Error?> CommitAsync(IDatabaseSession session, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var committed = await session.CommitAsync(CancellationToken.None);
        if (committed.IsSuccess)
        {
            return null;
        }

        await RollbackQuietlyAsync(session);
        var error = committed.Error!;

        // Found dead before the commit was sent, the transaction is gone; lost while it ran, only the server knows.
        var undone = error.Code.EndsWith(".connection_lost_in_transaction", StringComparison.Ordinal);
        var unknown = !undone
            && (ConnectionLoss.Is(error) || error.Category == ErrorCategory.Timeout || error.Code.EndsWith(".session_closed", StringComparison.Ordinal));
        return unknown ? error with { Code = CommitUnknown } : error;
    }

    /// <summary>Undoes the transaction. It may already be gone (a broken connection); the outcome of the operation is reported either way.</summary>
    public static async Task RollbackQuietlyAsync(IDatabaseSession session) => _ = await session.RollbackAsync(CancellationToken.None);
}
