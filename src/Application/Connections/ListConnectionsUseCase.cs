using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Connections;

/// <summary>Lists profiles ordered by name.</summary>
internal sealed class ListConnectionsUseCase(IConnectionProfileRepository profiles) : IListConnectionsUseCase
{
    public async Task<Result<IReadOnlyList<ConnectionProfileDto>>> ExecuteAsync(CancellationToken cancellationToken)
    {
        var listed = await profiles.ListAsync(cancellationToken);
        return listed.Map<IReadOnlyList<ConnectionProfileDto>>(items => items
            .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.ToDto())
            .ToArray());
    }
}
