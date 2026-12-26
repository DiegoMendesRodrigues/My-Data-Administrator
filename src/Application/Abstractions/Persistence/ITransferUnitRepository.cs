using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>Tables a unit of a batch transfer is about to create in a database without transactional DDL. Names only.</summary>
public sealed record TransferUnit(Guid Id, ConnectionId ConnectionId, string? Database, IReadOnlyList<string> Tables, DateTimeOffset CreatedAtUtc);

/// <summary>Local record of the units in flight or left behind (ADR-MDA-073).</summary>
public interface ITransferUnitRepository
{
    /// <summary>Adds a unit before anything is created.</summary>
    Task<Result<Unit>> AddAsync(TransferUnit unit, CancellationToken cancellationToken);

    /// <summary>Removes a unit that ended complete or completely undone, or that the user checked.</summary>
    Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists the units, newest first.</summary>
    Task<Result<IReadOnlyList<TransferUnit>>> ListAsync(CancellationToken cancellationToken);
}
