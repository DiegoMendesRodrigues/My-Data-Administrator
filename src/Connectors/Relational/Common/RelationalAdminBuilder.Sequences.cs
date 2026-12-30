using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>Creating and altering sequences (ADR-MDA-093): only numbers and a quoted name reach the script.</summary>
public sealed partial class RelationalAdminBuilder
{
    /// <summary>Whether the first value of a new sequence depends on the version of Firebird.</summary>
    public const string NoteSequenceFirstValue = "sequence_first_value";

    /// <inheritdoc />
    public SequenceOptions SequenceOptions
    {
        get
        {
            const SequenceOptions All = SequenceOptions.Start | SequenceOptions.Increment | SequenceOptions.Bounds
                | SequenceOptions.Cycle | SequenceOptions.Cache | SequenceOptions.Restart | SequenceOptions.Alter;
            return flavor switch
            {
                AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.Db2 => All,
                AdminFlavor.MySql => IsMariaDb ? All : SequenceOptions.None,
                AdminFlavor.Oracle => All & ~SequenceOptions.Restart,
                AdminFlavor.Firebird => SequenceOptions.Start | SequenceOptions.Increment | SequenceOptions.Restart | SequenceOptions.Alter,
                AdminFlavor.DuckDb => SequenceOptions.Start | SequenceOptions.Increment | SequenceOptions.Bounds | SequenceOptions.Cycle,
                _ => SequenceOptions.None,
            };
        }
    }

    /// <inheritdoc />
    public Result<DatabaseCommand>? BuildSequenceRead(string objectId)
    {
        if (!SequenceOptions.HasFlag(SequenceOptions.Alter)
            || !RelationalObjectId.TryParse(objectId, out var target) || target.Kind != DatabaseObjectKind.Sequence)
        {
            return null;
        }

        var parts = target.Parts;
        if (flavor == AdminFlavor.Firebird)
        {
            return Lookup(
                """
                SELECT RDB$INITIAL_VALUE, RDB$GENERATOR_INCREMENT, NULL, NULL, 0, NULL
                FROM RDB$GENERATORS WHERE RDB$GENERATOR_NAME = @name
                """,
                ("name", parts[0]));
        }

        if (parts.Count != 2)
        {
            return null;
        }

        return flavor switch
        {
            AdminFlavor.PostgreSql => Lookup(
                """
                SELECT start_value, increment_by, min_value, max_value, CASE WHEN cycle THEN 1 ELSE 0 END, cache_size
                FROM pg_catalog.pg_sequences WHERE schemaname = @schema AND sequencename = @name
                """,
                ("schema", parts[0]), ("name", parts[1])),
            AdminFlavor.SqlServer => Lookup(
                """
                SELECT CAST(start_value AS decimal(38,0)), CAST(increment AS decimal(38,0)), CAST(minimum_value AS decimal(38,0)),
                    CAST(maximum_value AS decimal(38,0)), CAST(is_cycling AS int), cache_size
                FROM sys.sequences WHERE object_id = OBJECT_ID(@name)
                """,
                ("name", Qualified(target))),
            AdminFlavor.MySql => Lookup("SELECT start_value, increment, minimum_value, maximum_value, cycle_option, cache_size FROM " + Qualified(target)),
            AdminFlavor.Oracle => Lookup(
                """
                SELECT NULL, increment_by, min_value, max_value, CASE cycle_flag WHEN 'Y' THEN 1 ELSE 0 END, cache_size
                FROM all_sequences WHERE sequence_owner = :o AND sequence_name = :n
                """,
                ("o", parts[0]), ("n", parts[1])),
            AdminFlavor.Db2 => Lookup(
                """
                SELECT START, INCREMENT, MINVALUE, MAXVALUE, CASE CYCLE WHEN 'Y' THEN 1 ELSE 0 END, CACHE
                FROM SYSCAT.SEQUENCES WHERE SEQSCHEMA = @owner AND SEQNAME = @name
                """,
                ("owner", parts[0]), ("name", parts[1])),
            _ => null,
        };
    }

    private Result<AdminScript> CreateSequence(AdminActionRequest request)
    {
        if (SequenceOptions == SequenceOptions.None)
        {
            return NoSequences();
        }

        var name = Name(request.Name);
        if (name.IsFailure)
        {
            return name.Error!;
        }

        // A database without schemas has no target object.
        IReadOnlyList<string> parts = [name.Value];
        if (flavor != AdminFlavor.Firebird)
        {
            if (!RelationalObjectId.TryParse(request.TargetObjectId, out var schema) || schema.Kind != DatabaseObjectKind.Schema)
            {
                return Error.Validation("admin.target_invalid", "The action needs a schema.");
            }

            parts = [.. schema.Parts, name.Value];
        }

        var spec = request.Sequence ?? new SequenceSpec();
        var clauses = Clauses(spec, alter: false);
        if (clauses.IsFailure)
        {
            return clauses.Error!;
        }

        var notes = new List<string>();
        if (flavor is AdminFlavor.MySql or AdminFlavor.Oracle)
        {
            notes.Add(NoteImplicitCommit);
        }
        else if (flavor == AdminFlavor.Firebird)
        {
            notes.Add(NoteSequenceFirstValue);
        }

        var type = flavor is AdminFlavor.SqlServer or AdminFlavor.Db2 ? " AS BIGINT" : string.Empty;
        var text = "CREATE SEQUENCE " + string.Join('.', parts.Select(dialect.Quote)) + type + clauses.Value;
        return new AdminScript(text, false, string.Join('.', parts), notes);
    }

    private Result<AdminScript> AlterSequence(AdminActionRequest request, RelationalObjectId target, List<string> notes)
    {
        if (!SequenceOptions.HasFlag(SequenceOptions.Alter) || target.Kind != DatabaseObjectKind.Sequence)
        {
            return NoSequences();
        }

        var clauses = Clauses(request.Sequence ?? new SequenceSpec(), alter: true);
        if (clauses.IsFailure)
        {
            return clauses.Error!;
        }

        if (clauses.Value.Length == 0)
        {
            return Error.Validation("admin.sequence_unchanged", "Nothing was changed.");
        }

        if (flavor is AdminFlavor.MySql or AdminFlavor.Oracle)
        {
            notes.Add(NoteImplicitCommit);
        }

        return new AdminScript("ALTER SEQUENCE " + Qualified(target) + clauses.Value, false, string.Join('.', target.Parts), notes);
    }

    private Result<string> Clauses(SequenceSpec spec, bool alter)
    {
        var options = SequenceOptions;
        decimal?[] numbers = [spec.Start, spec.Increment, spec.Minimum, spec.Maximum, spec.Restart];
        if (numbers.Any(n => n is { } value && value != decimal.Truncate(value))
            || spec.Increment == 0 || spec.Cache < 0 || spec.Minimum > spec.Maximum
            || (spec.Start is not null && (alter || !options.HasFlag(SequenceOptions.Start)))
            || (spec.Restart is not null && (!alter || !options.HasFlag(SequenceOptions.Restart)))
            || ((spec.Minimum ?? spec.Maximum) is not null && !options.HasFlag(SequenceOptions.Bounds))
            || (spec.Cycle is not null && !options.HasFlag(SequenceOptions.Cycle))
            || (spec.Cache is not null && !options.HasFlag(SequenceOptions.Cache)))
        {
            return Error.Validation("admin.sequence_invalid", "A value of the sequence is not valid for this database.");
        }

        static string Number(decimal value) => decimal.Truncate(value).ToString("0", CultureInfo.InvariantCulture);
        var text = new StringBuilder();
        if (spec.Start is { } start)
        {
            text.Append(" START WITH ").Append(Number(start));
        }

        if (spec.Restart is { } restart)
        {
            text.Append(" RESTART WITH ").Append(Number(restart));
        }

        if (spec.Increment is { } increment)
        {
            text.Append(" INCREMENT BY ").Append(Number(increment));
        }

        if (spec.Minimum is { } minimum)
        {
            text.Append(" MINVALUE ").Append(Number(minimum));
        }

        if (spec.Maximum is { } maximum)
        {
            text.Append(" MAXVALUE ").Append(Number(maximum));
        }

        // Oracle and MariaDB write the negations as one word.
        var joined = flavor is AdminFlavor.Oracle or AdminFlavor.MySql;
        if (spec.Cache is { } cache)
        {
            // Where a cache of one value is refused, asking for none is the same thing.
            text.Append(cache > 1 || (cache == 1 && flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.MySql)
                ? " CACHE " + cache.ToString(CultureInfo.InvariantCulture)
                : flavor == AdminFlavor.PostgreSql ? " CACHE 1" : joined ? " NOCACHE" : " NO CACHE");
        }

        if (spec.Cycle is { } cycle)
        {
            text.Append(cycle ? " CYCLE" : joined ? " NOCYCLE" : " NO CYCLE");
        }

        return text.ToString();
    }

    private static Error NoSequences() => Error.Unsupported("admin.sequence_unsupported", "This database has no such sequences.");
}
