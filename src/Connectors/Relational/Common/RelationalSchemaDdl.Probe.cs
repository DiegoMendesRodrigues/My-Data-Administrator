using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>Reads that count, before a transfer, the rows a rule of the target would refuse (ADR-MDA-073). Never a value.</summary>
internal sealed partial class RelationalSchemaDdl
{
    public Result<DatabaseCommand> Probe(SchemaProbe probe)
    {
        ArgumentNullException.ThrowIfNull(probe);
        var columns = probe.Columns.Concat(probe.ReferencedColumns ?? []).ToList();
        if (probe.Columns.Count == 0 || columns.Any(c => !ValidName(c, MaxName)) || !ValidName(probe.Table.Name, MaxName)
            || (probe.Table.Schema is not null && !ValidName(probe.Table.Schema, MaxName)))
        {
            return Error.Validation("ddl.name_invalid", "A name of the check is not valid.");
        }

        var table = Qualified(probe.Table.Schema, probe.Table.Name);
        var notNull = string.Join(" AND ", probe.Columns.Select(c => dialect.Quote(c) + " IS NOT NULL"));
        switch (probe.Kind)
        {
            case SchemaProbeKind.OrphanRows:
                if (probe.ReferencedTable is not { } parent || !ValidName(parent, MaxName) || probe.ReferencedColumns?.Count != probe.Columns.Count)
                {
                    return Error.Validation("ddl.name_invalid", "A name of the check is not valid.");
                }

                var match = string.Join(" AND ", probe.Columns.Select((c, i) => $"mda_p.{dialect.Quote(probe.ReferencedColumns[i])} = mda_c.{dialect.Quote(c)}"));
                var filled = string.Join(" AND ", probe.Columns.Select(c => $"mda_c.{dialect.Quote(c)} IS NOT NULL"));
                return Read($"SELECT COUNT(*) FROM {table} mda_c WHERE {filled} AND NOT EXISTS (SELECT 1 FROM {Qualified(probe.ReferencedSchema, parent)} mda_p WHERE {match})");

            case SchemaProbeKind.DuplicateKeys:
                var groups = probe.Columns.Select(c =>
                {
                    var quoted = dialect.Quote(c);
                    if (probe.TextColumns?.Contains(c, StringComparer.Ordinal) != true)
                    {
                        return quoted;
                    }

                    return probe.IgnoreCase ? $"LOWER(RTRIM({quoted}))" : $"RTRIM({quoted})";
                });
                return Read($"SELECT COUNT(*) FROM (SELECT 1 AS mda_one FROM {table} WHERE {notNull} GROUP BY {string.Join(", ", groups)} HAVING COUNT(*) > 1) mda_d");

            case SchemaProbeKind.MaxTextLength:
                var column = dialect.Quote(probe.Columns[0]);
                // Bytes where characters are not cheap to count in UTF-16 units: never less than the units of the target.
                var length = flavor switch
                {
                    AdminFlavor.Sqlite => $"LENGTH(CAST({column} AS BLOB))",
                    AdminFlavor.PostgreSql => $"OCTET_LENGTH(CAST({column} AS text))",
                    AdminFlavor.DuckDb => $"strlen(CAST({column} AS VARCHAR))",
                    AdminFlavor.SqlServer => $"DATALENGTH(CAST({column} AS nvarchar(max))) / 2",
                    AdminFlavor.MySql => $"CHAR_LENGTH({column})",
                    _ => $"LENGTH({column})",
                };
                return Read($"SELECT MAX({length}) FROM {table}");

            default:
                return Error.Validation("schema.probe_unsupported", "This check of the rows is not known.");
        }

        static DatabaseCommand Read(string text) => new(text, new Dictionary<string, object?>(), null, true);
    }

    private string Qualified(string? schema, string name) => schema is null ? dialect.Quote(name) : dialect.Quote(schema) + "." + dialect.Quote(name);
}
