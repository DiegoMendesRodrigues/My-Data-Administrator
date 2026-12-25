using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Contracts.Tasks;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="ISavedTaskRepository"/>.</summary>
internal sealed class SavedTaskRepository(MdaDbContext db) : ISavedTaskRepository
{
    public async Task<Result<IReadOnlyList<SavedTaskDto>>> ListAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        var connection = connectionId.ToString("D");
        var records = await db.SavedTasks.AsNoTracking()
            .Where(x => x.ConnectionId == connection)
            .OrderBy(x => x.Name).ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        return records.Select(r => new SavedTaskDto(Guid.Parse(r.Id), connectionId, r.Name, Enum.Parse<SavedTaskKind>(r.Kind), r.Content)).ToArray();
    }

    public async Task<Result<Unit>> SaveAsync(SavedTaskDto task, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);
        var id = task.Id.ToString("D");
        var record = await db.SavedTasks.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (record is null)
        {
            db.SavedTasks.Add(record = new SavedTaskRecord { Id = id });
        }

        record.ConnectionId = task.ConnectionId.ToString("D");
        record.Name = task.Name;
        record.Kind = task.Kind.ToString();
        record.Content = task.Content;
        return await db.TrySaveAsync("The task could not be saved.", cancellationToken);
    }

    public async Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var text = id.ToString("D");
        await db.SavedTasks.Where(x => x.Id == text).ExecuteDeleteAsync(cancellationToken);
        return Unit.Value;
    }
}
