using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>Schema reader of a connector that does not read its structure yet; always fails with a capability error.</summary>
public sealed class UnsupportedSchemaReader : ISchemaReader
{
    /// <inheritdoc />
    public Task<Result<SchemaSnapshot>> ReadAsync(IDatabaseSession session, string? schema, CancellationToken cancellationToken) =>
        Task.FromResult<Result<SchemaSnapshot>>(Error.Unsupported("schema.unsupported", "This connector does not read the structure of the database."));
}
