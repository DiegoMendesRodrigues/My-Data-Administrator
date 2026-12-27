using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Creates the file of an embedded database (ADR-MDA-092).</summary>
public interface ICreateLocalDatabaseUseCase
{
    /// <summary>The extension of the files of a connector, or null when it cannot create one.</summary>
    string? ExtensionOf(string connectorId);

    /// <summary>Creates the database at a full path that does not exist.</summary>
    Task<Result<Unit>> ExecuteAsync(string connectorId, string path, CancellationToken cancellationToken);
}
