using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Admin;

internal sealed class ReadSequenceUseCase(ISessionManager sessions) : IReadSequenceUseCase
{
    public async Task<Result<SequenceSpec>> ExecuteAsync(Guid sessionId, string objectId, CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.AdminActions.BuildSequenceRead(objectId) is not { IsSuccess: true } read)
        {
            return Error.Unsupported("admin.sequence_unsupported", "This database has no such sequences.");
        }

        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                var run = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, read.Value, null, linked.Token);
                if (run.IsFailure)
                {
                    return run.IsCancelled ? Result<SequenceSpec>.Cancelled() : run.Error!;
                }

                if (run.Value.ResultSets.Count > 0)
                {
                    await foreach (var row in run.Value.ResultSets[0].Rows.WithCancellation(linked.Token))
                    {
                        return row.Count == 6
                            ? new SequenceSpec(Number(row[0]), Number(row[1]), Number(row[2]), Number(row[3]), Number(row[4]) is { } cycle ? cycle != 0 : null, (long?)Number(row[5]))
                            : Error.Unsupported("admin.sequence_unsupported", "The settings of the sequence cannot be read.");
                    }
                }

                return Error.NotFound("admin.target_not_found", "The object no longer exists.");
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<SequenceSpec>.Cancelled();
            }
        }
    }

    // A value wider than a decimal (an Oracle maximum) is left out: it is shown empty and kept as it is.
    private static decimal? Number(object? value) => value switch
    {
        null or DBNull => null,
        _ => decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null,
    };
}
