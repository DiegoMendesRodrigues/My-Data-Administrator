using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Reads the structure of the database of an open session (reverse engineering, RF-MDA-040).</summary>
public interface IReadSchemaUseCase
{
    /// <summary>Executes the use case; <paramref name="schema"/> limits the read to one schema.</summary>
    Task<Result<SchemaSnapshot>> ExecuteAsync(Guid sessionId, string? schema, CancellationToken cancellationToken);
}
