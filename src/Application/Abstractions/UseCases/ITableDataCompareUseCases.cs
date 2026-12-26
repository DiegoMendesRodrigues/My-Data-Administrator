using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Comparison;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Compares the rows of two tables (RF-MDA-045, ADR-MDA-076). It only reads.</summary>
public interface ICompareTableDataUseCase
{
    /// <summary>The columns of the two tables, paired by name, and what identifies a row.</summary>
    Task<Result<DataCompareColumnsDto>> DescribeAsync(DataCompareRequest request, CancellationToken cancellationToken);

    /// <summary>Compares all the rows.</summary>
    Task<Result<DataComparisonDto>> CompareAsync(
        DataCompareRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Reads the cells of some differences, to show them.</summary>
    Task<Result<IReadOnlyList<DifferenceRowDto>>> ReadRowsAsync(
        DataComparisonDto comparison, IReadOnlyList<DataDifference> differences, CancellationToken cancellationToken);
}

/// <summary>Takes the differences of a comparison to the target table, in one transaction (RN-MDA-009).</summary>
public interface ISyncTableDataUseCase
{
    /// <summary>Without a token it only asks for the confirmation.</summary>
    Task<Result<SyncDataResultDto>> ExecuteAsync(
        SyncDataRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);
}
