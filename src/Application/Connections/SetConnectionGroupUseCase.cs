using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Connections;

/// <summary>Moves a profile between groups without touching its settings or its secret.</summary>
internal sealed class SetConnectionGroupUseCase(IConnectionProfileRepository profiles, TimeProvider timeProvider) : ISetConnectionGroupUseCase
{
    public async Task<Result<Unit>> ExecuteAsync(Guid id, string? group, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
        {
            return ApplicationErrors.InvalidIdentifier("connection");
        }

        var found = await profiles.GetAsync(new ConnectionId(id), cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var moved = found.Value.MoveToGroup(group, timeProvider.GetUtcNow());
        if (moved.IsFailure)
        {
            return moved.Error;
        }

        var saved = await profiles.UpdateAsync(found.Value, cancellationToken);
        return saved.IsFailure ? saved.Error : Unit.Value;
    }
}
