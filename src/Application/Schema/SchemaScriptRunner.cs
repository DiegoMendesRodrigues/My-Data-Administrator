using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Common;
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
                if (await SessionTransactions.CommitAsync(handle.Session, cancellationToken) is { } refused)
                {
                    var unknown = refused.Code == SessionTransactions.CommitUnknown;
                    return (unknown ? MigrationStatus.Failed : MigrationStatus.RolledBack, 0, refused.Code, refused.Message, null);
                }
            }

            return (MigrationStatus.Applied, applied, null, null, null);
        }
        catch (OperationCanceledException)
        {
            if (transactional)
            {
                await SessionTransactions.RollbackQuietlyAsync(handle.Session);
                return (MigrationStatus.Cancelled, 0, null, null, null);
            }

            return (MigrationStatus.Cancelled, applied, null, null, null);
        }
        catch when (transactional)
        {
            // What a driver throws unexpectedly must not leave the session inside the transaction.
            await SessionTransactions.RollbackQuietlyAsync(handle.Session);
            throw;
        }
    }

    private static async Task<(MigrationStatus Status, int Applied, string? ErrorCode, string? Message, int? FailedStep)> FailAsync(
        SessionHandle handle, bool transactional, int applied, int step, string code, string message)
    {
        if (transactional)
        {
            await SessionTransactions.RollbackQuietlyAsync(handle.Session);
            return (MigrationStatus.RolledBack, 0, code, message, step);
        }

        return (applied > 0 ? MigrationStatus.PartiallyApplied : MigrationStatus.Failed, applied, code, message, step);
    }
}
