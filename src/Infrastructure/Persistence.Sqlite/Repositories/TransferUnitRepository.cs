using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="ITransferUnitRepository"/>. One name of table per line.</summary>
internal sealed class TransferUnitRepository(MdaDbContext db) : ITransferUnitRepository
{
    public async Task<Result<Unit>> AddAsync(TransferUnit unit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unit);
        db.TransferUnits.Add(new TransferUnitRecord
        {
            Id = unit.Id.ToString("D"),
            ConnectionId = unit.ConnectionId.Value.ToString("D"),
            DatabaseName = unit.Database,
            Tables = string.Join('\n', unit.Tables),
            CreatedAtUtc = UtcText.Format(unit.CreatedAtUtc),
        });
        return await db.TrySaveAsync("The record of the transfer could not be saved.", cancellationToken);
    }

    public async Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken)
    {
        var key = id.ToString("D");
        await db.TransferUnits.Where(x => x.Id == key).ExecuteDeleteAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<TransferUnit>>> ListAsync(CancellationToken cancellationToken)
    {
        var records = await db.TransferUnits.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc).ToListAsync(cancellationToken);
        return records.Select(r => new TransferUnit(
            Guid.Parse(r.Id), new ConnectionId(Guid.Parse(r.ConnectionId)), r.DatabaseName, r.Tables.Split('\n'), UtcText.Parse(r.CreatedAtUtc))).ToArray();
    }
}
