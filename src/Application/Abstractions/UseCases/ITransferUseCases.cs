using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Lists the tables of an open session (the user picks the source and the target of a transfer from them).</summary>
public interface IListTablesUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<IReadOnlyList<TableRefDto>>> ExecuteAsync(Guid sessionId, CancellationToken cancellationToken);
}

/// <summary>Copies a table into a table of another open session: analysis and confirmation first, then one transaction (RF-MDA-044, ADR-MDA-027).</summary>
public interface ITransferTableUseCase
{
    /// <summary>Executes the use case; without a token it only analyses.</summary>
    Task<Result<TransferReportDto>> ExecuteAsync(TransferRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);
}

/// <summary>Copies the data of a whole database into empty tables of another connection (ADR-MDA-064).</summary>
public interface ICopyDatabaseUseCase
{
    /// <summary>Without a token only analyses and returns the confirmation; with it, copies in one transaction.</summary>
    Task<Result<CopyDatabaseReportDto>> ExecuteAsync(CopyDatabaseRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);
}
