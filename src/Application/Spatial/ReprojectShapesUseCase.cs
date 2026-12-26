using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Spatial;

/// <summary>
/// Sends the shapes of the map back to their own server to be reprojected (ADR-MDA-079). It is a read: the generated text must be
/// classified as one, so it also runs in a read-only profile, and it enters neither the history nor the audit.
/// </summary>
internal sealed class ReprojectShapesUseCase(
    ISessionManager sessions,
    IStatementClassifier classifier,
    QueryExecutionLimits limits,
    TimeProvider timeProvider) : IReprojectShapesUseCase
{
    public async Task<Result<IReadOnlyList<byte[]?>>> ExecuteAsync(ReprojectShapesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.SpatialReprojector is not { } reprojector)
        {
            return Error.Unsupported("spatial.reproject_unsupported", "This database cannot reproject shapes.");
        }

        if (request.Srid <= 0 || request.Shapes.Count == 0 || request.Shapes.Count > reprojector.MaxShapes)
        {
            return Error.Validation("spatial.request_invalid", "The reprojection request is not valid.");
        }

        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            using var userOrClosing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(limits.DefaultCommandTimeoutSeconds), timeProvider);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(userOrClosing.Token, timeout.Token);
            try
            {
                var located = await ReadAsync(handle, reprojector.BuildLocateCommand(), linked.Token);
                if (located.IsFailure)
                {
                    return located.IsCancelled ? Result<IReadOnlyList<byte[]?>>.Cancelled() : located.Error!;
                }

                if (located.Value is not [[string location, ..], ..])
                {
                    return Error.Unsupported("spatial.extension_missing", "The spatial extension is not installed in this database.");
                }

                var rows = await ReadAsync(handle, reprojector.BuildReprojectCommand(location, request.Srid, request.Shapes), linked.Token);
                if (rows.IsFailure)
                {
                    return rows.IsCancelled ? Result<IReadOnlyList<byte[]?>>.Cancelled() : rows.Error!;
                }

                var result = new byte[]?[request.Shapes.Count];
                foreach (var row in rows.Value)
                {
                    var index = Convert.ToInt32(row[0], CultureInfo.InvariantCulture);
                    if (index >= 0 && index < result.Length)
                    {
                        result[index] = row[1] as byte[];
                    }
                }

                return Result<IReadOnlyList<byte[]?>>.Success(result);
            }
            catch (OperationCanceledException) when (userOrClosing.IsCancellationRequested)
            {
                return Result<IReadOnlyList<byte[]?>>.Cancelled();
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                return ApplicationErrors.QueryTimeout;
            }
        }
    }

    private async Task<Result<IReadOnlyList<IReadOnlyList<object?>>>> ReadAsync(SessionHandle handle, DatabaseCommand command, CancellationToken cancellationToken)
    {
        if (classifier.Classify(handle.Context.ConnectorId.Value, command.Text) != StatementIntent.Read)
        {
            return new Error("spatial.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider);
        }

        var executed = await handle.Connector.QueryExecutor.ExecuteAsync(
            handle.Session, command with { TimeoutSeconds = limits.DefaultCommandTimeoutSeconds }, null, cancellationToken);
        if (executed.IsFailure)
        {
            return executed.IsCancelled ? Result<IReadOnlyList<IReadOnlyList<object?>>>.Cancelled() : executed.Error!;
        }

        var rows = new List<IReadOnlyList<object?>>();
        if (executed.Value.ResultSets.FirstOrDefault() is { } set)
        {
            await foreach (var row in set.Rows.WithCancellation(cancellationToken))
            {
                rows.Add(row);
            }
        }

        return Result<IReadOnlyList<IReadOnlyList<object?>>>.Success(rows);
    }
}
