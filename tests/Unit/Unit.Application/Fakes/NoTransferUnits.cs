using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.UnitTests.Application.Fakes;

internal sealed class NoTransferUnits : ITransferUnitRepository
{
    public Task<Result<Unit>> AddAsync(TransferUnit unit, CancellationToken cancellationToken) => Task.FromResult(Result.Success());

    public Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Result.Success());

    public Task<Result<IReadOnlyList<TransferUnit>>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<TransferUnit>>.Success([]));
}
