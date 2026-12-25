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

/// <summary>Tests what the connection form holds, without saving anything.</summary>
public interface ITestConnectionSettingsUseCase
{
    /// <summary>
    /// Connects with the data of <paramref name="request"/>. With <paramref name="existingId"/> and no typed password,
    /// the stored password of that connection is used.
    /// </summary>
    Task<Result<ConnectionTestDto>> ExecuteAsync(CreateConnectionRequest request, Guid? existingId, CancellationToken cancellationToken);
}

/// <summary>Lists the official connectors available for new connections.</summary>
public interface IListConnectorsUseCase
{
    /// <summary>Returns the connectors ordered by display name.</summary>
    IReadOnlyList<ConnectorDto> Execute();
}

/// <summary>Moves a saved connection to another group of the explorer.</summary>
public interface ISetConnectionGroupUseCase
{
    /// <summary>Lists the connection under <paramref name="group"/>, or under none; nothing else of the profile changes.</summary>
    Task<Result<Unit>> ExecuteAsync(Guid id, string? group, CancellationToken cancellationToken);
}

/// <summary>Renames a saved connection.</summary>
public interface IRenameConnectionUseCase
{
    /// <summary>Changes only the name of a saved connection.</summary>
    Task<Result<Unit>> ExecuteAsync(Guid id, string name, CancellationToken cancellationToken);
}

/// <summary>Replaces only the saved password of a connection.</summary>
public interface IUpdateConnectionPasswordUseCase
{
    /// <summary>
    /// Replaces the saved password of a connection that still signs in as <paramref name="userName"/> (ADR-MDA-069).
    /// </summary>
    Task<Result<Unit>> ExecuteAsync(Guid connectionId, string? userName, string password, CancellationToken cancellationToken);
}

/// <summary>Updates a saved connection profile and its secret.</summary>
public interface IUpdateConnectionUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<ConnectionProfileDto>> ExecuteAsync(UpdateConnectionRequest request, CancellationToken cancellationToken);
}

/// <summary>Copies a saved profile, with its secret copied under a new reference.</summary>
public interface IDuplicateConnectionUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<ConnectionProfileDto>> ExecuteAsync(Guid connectionId, string newName, CancellationToken cancellationToken);
}

/// <summary>Deletes a saved profile and its secret; refused while the profile has open sessions.</summary>
public interface IDeleteConnectionUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<Unit>> ExecuteAsync(Guid connectionId, CancellationToken cancellationToken);
}
