using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Aggregation;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Groups and calculates over the loaded rows, a whole table or a whole query (RF-MDA-037, ADR-MDA-075). Reads only.</summary>
public interface IAggregateDataUseCase
{
    /// <summary>Whether the connector of the session can calculate over a whole table or query.</summary>
    Task<bool> CanReadAllAsync(Guid sessionId);

    /// <summary>Calculates over rows already read; nothing is sent to the database.</summary>
    Task<Result<AggregateResult>> AggregateRowsAsync(RowsAggregateRequest request, CancellationToken cancellationToken);

    /// <summary>Asks the server to group a whole table or view, keeping the filters of the grid.</summary>
    Task<Result<AggregateResult>> AggregateTableAsync(TableAggregateRequest request, CancellationToken cancellationToken);

    /// <summary>Runs one read statement again and calculates it row by row, without changing its text.</summary>
    Task<Result<AggregateResult>> AggregateQueryAsync(
        QueryAggregateRequest request,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken);
}
