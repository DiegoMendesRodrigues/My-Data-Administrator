using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// Creates the file of an embedded database (ADR-MDA-092). Opening a connection still never creates one: only this port does,
/// and only at a path that does not exist.
/// </summary>
public interface ILocalDatabaseCreator
{
    /// <summary>Usual extension of the file, with the dot.</summary>
    string Extension { get; }

    /// <summary>Creates an empty database at <paramref name="path"/>, which must not exist.</summary>
    Task<Result<Unit>> CreateAsync(string path, CancellationToken cancellationToken);
}
