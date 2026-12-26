using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Units a batch transfer may have left behind (ADR-MDA-073). Nothing is ever removed from a database here.</summary>
public interface ITransferLeftoverUseCases
{
    /// <summary>Units still recorded.</summary>
    Task<Result<IReadOnlyList<TransferLeftoverDto>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Forgets a unit the user checked.</summary>
    Task<Result<Unit>> DismissAsync(Guid id, CancellationToken cancellationToken);
}
