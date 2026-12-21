using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// Reads the structure of a database from its catalogs into a neutral <see cref="SchemaSnapshot"/>
/// (RF-MDA-040, ADR-MDA-025). It never parses SQL text and never changes the database.
/// </summary>
public interface ISchemaReader
{
    /// <summary>Reads the tables of the session's database; <paramref name="schema"/> limits the read to one schema (<c>null</c> reads every user schema).</summary>
    Task<Result<SchemaSnapshot>> ReadAsync(IDatabaseSession session, string? schema, CancellationToken cancellationToken);
}
