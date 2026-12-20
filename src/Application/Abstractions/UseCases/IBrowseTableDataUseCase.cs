using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Reads one page of a table or view, sorted and filtered on the server (RF-MDA-030).</summary>
public interface IBrowseTableDataUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<DataPageDto>> ExecuteAsync(BrowseTableRequest request, CancellationToken cancellationToken);
}
