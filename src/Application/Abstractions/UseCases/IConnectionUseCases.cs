using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Creates a connection profile and stores its secret in the OS secret store.</summary>
public interface ICreateConnectionUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<ConnectionProfileDto>> ExecuteAsync(CreateConnectionRequest request, CancellationToken cancellationToken);
}

/// <summary>Lists saved connection profiles.</summary>
public interface IListConnectionsUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<IReadOnlyList<ConnectionProfileDto>>> ExecuteAsync(CancellationToken cancellationToken);
}

/// <summary>Tests a saved connection profile.</summary>
public interface ITestConnectionUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<ConnectionTestDto>> ExecuteAsync(Guid connectionId, CancellationToken cancellationToken);
}
