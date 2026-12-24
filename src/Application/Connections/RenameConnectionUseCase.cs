using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Connections;

/// <summary>Renames a profile without touching its settings or its secret.</summary>
internal sealed class RenameConnectionUseCase(IConnectionProfileRepository profiles, TimeProvider timeProvider) : IRenameConnectionUseCase
{
    public async Task<Result<Unit>> ExecuteAsync(Guid id, string name, CancellationToken cancellationToken)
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

        var renamed = found.Value.Rename(name, timeProvider.GetUtcNow());
        if (renamed.IsFailure)
        {
            return renamed.Error;
        }

        var saved = await profiles.UpdateAsync(found.Value, cancellationToken);
        return saved.IsFailure ? saved.Error : Unit.Value;
    }
}
