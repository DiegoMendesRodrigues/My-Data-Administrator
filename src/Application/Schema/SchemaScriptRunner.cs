using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Domain.Migration;

namespace MyDataAdministrator.Application.Schema;

/// <summary>Runs the steps of a generated script: in one transaction when the dialect allows, otherwise up to the first failure.</summary>
internal static class SchemaScriptRunner
{
    public static async Task<(MigrationStatus Status, int Applied, string? ErrorCode, string? Message, int? FailedStep)> RunAsync(
        SessionHandle handle, IReadOnlyList<SchemaScriptStatement> statements, bool transactional, int timeoutSeconds, CancellationToken cancellationToken)
    {
        if (transactional)
        {
            var begun = await handle.Session.BeginTransactionAsync(new TransactionOptions(null, false), cancellationToken);
            if (begun.IsFailure)
            {
                return begun.IsCancelled
                    ? (MigrationStatus.Cancelled, 0, null, null, null)
                    : (MigrationStatus.Failed, 0, begun.Error!.Code, begun.Error.Message, 1);
            }
        }

        var applied = 0;
        try
        {
            for (var i = 0; i < statements.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var command = new DatabaseCommand(statements[i].Text, new Dictionary<string, object?>(), timeoutSeconds, false);
                var executed = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, cancellationToken);
                if (executed.IsFailure)
                {
                    if (executed.IsCancelled)
                    {
                        throw new OperationCanceledException(cancellationToken);
                    }

                    return await FailAsync(handle, transactional, applied, i + 1, executed.Error!.Code, executed.Error.Message);
                }

                applied++;
            }

            if (transactional)
            {
                var committed = await handle.Session.CommitAsync(cancellationToken);
                if (committed.IsFailure)
                {
                    _ = await handle.Session.RollbackAsync(CancellationToken.None);
                    return (MigrationStatus.RolledBack, 0, committed.Error!.Code, committed.Error.Message, null);
                }
            }

            return (MigrationStatus.Applied, applied, null, null, null);
        }
        catch (OperationCanceledException)
        {
            if (transactional)
            {
                // The transaction may already be gone (a broken connection); the outcome is reported either way.
                _ = await handle.Session.RollbackAsync(CancellationToken.None);
                return (MigrationStatus.Cancelled, 0, null, null, null);
            }

            return (MigrationStatus.Cancelled, applied, null, null, null);
        }
        catch when (transactional)
        {
            // What a driver throws unexpectedly must not leave the session inside the transaction.
            _ = await handle.Session.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private static async Task<(MigrationStatus Status, int Applied, string? ErrorCode, string? Message, int? FailedStep)> FailAsync(
        SessionHandle handle, bool transactional, int applied, int step, string code, string message)
    {
        if (transactional)
        {
            _ = await handle.Session.RollbackAsync(CancellationToken.None);
            return (MigrationStatus.RolledBack, 0, code, message, step);
        }

        return (applied > 0 ? MigrationStatus.PartiallyApplied : MigrationStatus.Failed, applied, code, message, step);
    }
}
