using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Tasks;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Catalog;

/// <summary>Saved tasks: kept in clear text in the local database, so one that looks like it carries a credential is refused.</summary>
internal sealed class SavedTaskUseCases(ISavedTaskRepository tasks, ISqlCredentialDetector credentials) : ISavedTaskUseCases
{
    private const int MaxName = 100;
    private const int MaxScript = 64 * 1024;
    private const int MaxPath = 1024;
    private const int MaxPerConnection = 200;

    public Task<Result<IReadOnlyList<SavedTaskDto>>> ListAsync(Guid connectionId, CancellationToken cancellationToken) =>
        tasks.ListAsync(connectionId, cancellationToken);

    public async Task<Result<SavedTaskDto>> SaveAsync(SavedTaskDto task, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);
        var clean = task with { Name = (task.Name ?? string.Empty).Trim() };
        if (clean.Name.Length is 0 or > MaxName)
        {
            return Error.Validation("task.name_invalid", "The task needs a name of up to 100 characters.");
        }

        var limit = clean.Kind == SavedTaskKind.Script ? MaxScript : MaxPath;
        if (string.IsNullOrWhiteSpace(clean.Content) || clean.Content.Length > limit)
        {
            return Error.Validation("task.content_invalid", "The task is empty or too long.");
        }

        if (clean.Kind == SavedTaskKind.Script && credentials.MayContainCredentials(clean.Content))
        {
            return Error.Validation("task.credential", "The script may carry a password, which is never kept in the local database.");
        }

        var list = await tasks.ListAsync(clean.ConnectionId, cancellationToken);
        if (list.IsFailure)
        {
            return list.Error!;
        }

        if (list.Value.Any(t => t.Id != clean.Id && t.Name.Equals(clean.Name, StringComparison.CurrentCultureIgnoreCase)))
        {
            return Error.Conflict("task.duplicate", "There is already a task with this name.");
        }

        if (clean.Id == Guid.Empty)
        {
            if (list.Value.Count >= MaxPerConnection)
            {
                return Error.Validation("task.too_many", "There are too many tasks for this connection.");
            }

            clean = clean with { Id = Guid.NewGuid() };
        }

        var saved = await tasks.SaveAsync(clean, cancellationToken);
        return saved.IsFailure ? saved.Error! : clean;
    }

    public Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken) => tasks.DeleteAsync(id, cancellationToken);
}
