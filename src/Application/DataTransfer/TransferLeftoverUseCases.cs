using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.DataTransfer;

internal sealed class TransferLeftoverUseCases(ITransferUnitRepository units, IConnectionProfileRepository profiles) : ITransferLeftoverUseCases
{
    public async Task<Result<IReadOnlyList<TransferLeftoverDto>>> ListAsync(CancellationToken cancellationToken)
    {
        var listed = await units.ListAsync(cancellationToken);
        if (listed.IsFailure)
        {
            return listed.Error!;
        }

        var result = new List<TransferLeftoverDto>();
        foreach (var unit in listed.Value)
        {
            var profile = await profiles.GetAsync(unit.ConnectionId, cancellationToken);
            result.Add(new TransferLeftoverDto(
                unit.Id, profile.IsSuccess ? profile.Value.Name : unit.ConnectionId.Value.ToString(), unit.Database, unit.Tables, unit.CreatedAtUtc));
        }

        return result;
    }

    public Task<Result<Unit>> DismissAsync(Guid id, CancellationToken cancellationToken) => units.RemoveAsync(id, cancellationToken);
}
