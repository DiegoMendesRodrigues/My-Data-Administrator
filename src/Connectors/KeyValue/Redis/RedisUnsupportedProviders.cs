using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>The write side does not exist in this connector (ADR-MDA-024): every call is refused and the capability says so.</summary>
internal sealed class RedisUnsupportedProviders : IDataEditProvider, IAdminActionProvider, ISqlLiteralFormatter, ISchemaReader
{
    public Task<Result<SchemaSnapshot>> ReadAsync(IDatabaseSession session, string? schema, CancellationToken cancellationToken) =>
        Task.FromResult<Result<SchemaSnapshot>>(RedisErrors.Unsupported("schema reads"));

    public Result<DatabaseCommand> BuildUpdate(DataEditTarget target, IReadOnlyList<EditValue> values, IReadOnlyList<object?> key) =>
        RedisErrors.Unsupported("edits");

    public Result<DatabaseCommand> BuildInsert(DataEditTarget target, IReadOnlyList<EditValue> values) =>
        RedisErrors.Unsupported("edits");

    public int MaxRowsPerInsert(int columnCount) => 1;

    public Result<DatabaseCommand> BuildInsertBatch(DataEditTarget target, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<object?>> rows) =>
        RedisErrors.Unsupported("imports");

    public Result<DatabaseCommand> BuildDelete(DataEditTarget target, IReadOnlyList<object?> key) =>
        RedisErrors.Unsupported("edits");

    public Result<AdminScript> Build(AdminActionRequest request) => RedisErrors.Unsupported("administrative actions");

    public Result<SchemaScript> BuildSchemaScript(ISchemaChange change, string sourceDialect) => RedisErrors.Unsupported("schema scripts");

    public string QuoteIdentifier(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    public string? QuoteObject(string objectId) => null;

    public string FormatLiteral(object? value, out string? warning)
    {
        warning = "Redis has no SQL literals.";
        return "NULL";
    }
}
