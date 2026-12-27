using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>The write side of a read-only connector: every call is refused, and the capabilities of the connector say so.</summary>
/// <param name="displayName">Product name shown in messages.</param>
/// <param name="unsupported">Builds the connector's error for something it does not support.</param>
public sealed class UnsupportedWriteProviders(string displayName, Func<string, Error> unsupported)
    : IDataEditProvider, IAdminActionProvider, ISqlLiteralFormatter, ISchemaReader
{
    /// <inheritdoc />
    public Task<Result<SchemaSnapshot>> ReadAsync(IDatabaseSession session, string? schema, CancellationToken cancellationToken) =>
        Task.FromResult<Result<SchemaSnapshot>>(unsupported("schema reads"));

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildUpdate(
        DataEditTarget target, IReadOnlyList<EditValue> values, IReadOnlyList<object?> key, IReadOnlyList<EditValue>? expected = null) =>
        unsupported("edits");

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildInsert(DataEditTarget target, IReadOnlyList<EditValue> values) => unsupported("edits");

    /// <inheritdoc />
    public int MaxRowsPerInsert(int columnCount) => 1;

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildInsertBatch(DataEditTarget target, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<object?>> rows) =>
        unsupported("imports");

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildDelete(DataEditTarget target, IReadOnlyList<object?> key) => unsupported("edits");

    /// <inheritdoc />
    public Result<AdminScript> Build(AdminActionRequest request) => unsupported("administrative actions");

    /// <inheritdoc />
    public Result<SchemaScript> BuildSchemaScript(ISchemaChange change, string sourceDialect) => unsupported("schema scripts");

    /// <inheritdoc />
    public string QuoteIdentifier(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    /// <inheritdoc />
    public string? QuoteObject(string objectId) => null;

    /// <inheritdoc />
    public string FormatLiteral(object? value, out string? warning)
    {
        warning = $"{displayName} has no SQL literals.";
        return "NULL";
    }
}
