using System.Collections;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Reflection;
using System.Text;
using DuckDB.NET.Data;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>DuckDB.NET specifics: errors by message class, snapshot isolation and nested values.</summary>
internal sealed class DuckDbProvider() : AdoNetProvider(DuckDbConnector.Id, "DuckDB")
{
    private static readonly MethodInfo GetFieldValue = typeof(DbDataReader).GetMethod(nameof(DbDataReader.GetFieldValue))!;

    public Error FileNotFound(string path) =>
        Error.NotFound($"{ErrorPrefix}.file_not_found", $"The DuckDB file '{path}' does not exist; the connector never creates database files.");

    public Error ReadOnlyMemory { get; } =
        Error.Validation("duckdb.read_only_memory", "DuckDB cannot open an in-memory database read-only; use a database file or a read-write profile.");

    public override string ParameterName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        // DuckDB.NET binds a parameter named "n" to $n in the command text.
        return name.TrimStart('@', ':', '$');
    }

    /// <summary>DuckDB runs every transaction with snapshot isolation.</summary>
    public override Result<IsolationLevel> ParseIsolationLevel(string? level) =>
        level?.Trim().ToUpperInvariant() switch
        {
            null or "" => IsolationLevel.Unspecified,
            "SNAPSHOT" => IsolationLevel.Snapshot,
            _ => IsolationUnsupported(level!),
        };

    /// <summary>
    /// Maps a DuckDB error. The engine reports most execution errors with the generic error type,
    /// so the class in the message ("Parser Error: ...") decides.
    /// </summary>
    public override Error MapException(DbException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var message = exception.Message;

        // A server answers over the PostgreSQL protocol, which puts its five-character state before the message.
        if (exception.SqlState is { Length: 5 } state)
        {
            if (message.StartsWith(state + ": ", StringComparison.Ordinal))
            {
                message = message[(state.Length + 2)..];
            }

            if (state.StartsWith("28", StringComparison.Ordinal))
            {
                return new Error($"{ErrorPrefix}.{state}", message, ErrorCategory.Authentication);
            }
        }

        if (message.StartsWith("DuckDBOpen failed: ", StringComparison.Ordinal))
        {
            message = message["DuckDBOpen failed: ".Length..];
        }

        var separator = message.IndexOf(" Error: ", StringComparison.Ordinal);
        var kind = separator > 0 ? message[..separator] : exception is DuckDBException duck ? duck.ErrorType.ToString() : "Unknown";
        var code = $"{ErrorPrefix}.{kind.Replace(' ', '_').ToLowerInvariant()}";
        return kind switch
        {
            "Parser" or "Syntax" or "Binder" or "Parameter Not Resolved" => new Error(code, message, ErrorCategory.Syntax),
            "Catalog" when message.Contains("already exists", StringComparison.OrdinalIgnoreCase) => Error.Conflict(code, message),
            "Catalog" => Error.NotFound(code, message),
            "Dependency" => new Error(code, message, ErrorCategory.Dependency),
            "Constraint" => new Error(code, message, ErrorCategory.Constraint),
            "Conversion" or "Out of Range" or "Mismatch Type" or "Invalid Type" => new Error(code, message, ErrorCategory.Conversion),
            "Interrupt" or "INTERRUPT" => Error.Cancelled,
            "Permission" => new Error(code, message, ErrorCategory.Authorization),
            "Invalid Input" when message.Contains("read-only mode", StringComparison.Ordinal) =>
                Error.Forbidden($"{ErrorPrefix}.read_only", "The session is read-only: " + message),
            "TransactionContext" or "Transaction" => new Error(code, message, ErrorCategory.Conflict),
            "IO" => new Error(code, message, ErrorCategory.Provider),
            _ => new Error(code, message, ErrorCategory.Provider),
        };
    }

    // The driver does not know some types (GEOMETRY, ADR-MDA-079) and throws while describing the column: that is an
    // unsupported result, not a failure of the application.
    public override Error? MapOtherException(Exception exception) =>
        exception is ArgumentException && exception.Message.StartsWith("Unrecognised type", StringComparison.Ordinal)
            ? Error.Unsupported($"{ErrorPrefix}.type_unsupported", "DuckDB returned a type that cannot be read. " + exception.Message)
            : base.MapOtherException(exception);

    public override object? ReadValue(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        try
        {
            if (reader.IsDBNull(ordinal))
            {
                return null;
            }

            return reader.GetValue(ordinal) switch
            {
                IEnumerable value and not string and not byte[] => Format(value),

                // HUGEINT (sum of BIGINT, for example): decimal when it fits, so grids can sort it.
                Int128 huge => huge >= (Int128)decimal.MinValue && huge <= (Int128)decimal.MaxValue ? (decimal)huge : huge.ToString(CultureInfo.InvariantCulture),
                UInt128 huge => huge <= (UInt128)decimal.MaxValue ? (decimal)huge : huge.ToString(CultureInfo.InvariantCulture),
                var value => value,
            };
        }
        catch (InvalidCastException) when (NullableListType(reader.GetFieldType(ordinal)) is { } listType)
        {
            // A list of a value type that holds NULL reads only as List<T?>.
            try
            {
                return Format(GetFieldValue.MakeGenericMethod(listType).Invoke(reader, [ordinal]));
            }
            catch (TargetInvocationException)
            {
                return $"<{reader.GetDataTypeName(ordinal)}>";
            }
        }
        catch (Exception ex) when (ex is InvalidCastException or NotSupportedException or OverflowException)
        {
            return $"<{reader.GetDataTypeName(ordinal)}>";
        }
    }

    /// <summary>Lists as <c>[1, NULL, 3]</c>, structs and maps as <c>{k: v}</c>, like the DuckDB CLI.</summary>
    internal static string Format(object? value)
    {
        var builder = new StringBuilder();
        Append(builder, value);
        return builder.ToString();
    }

    private static void Append(StringBuilder builder, object? value)
    {
        switch (value)
        {
            case null:
                builder.Append("NULL");
                break;
            case string or byte[]:
                builder.Append(value is byte[] bytes ? Convert.ToHexString(bytes) : (string)value);
                break;
            case IDictionary dictionary:
                builder.Append('{');
                var first = true;
                foreach (DictionaryEntry entry in dictionary)
                {
                    builder.Append(first ? string.Empty : ", ");
                    Append(builder, entry.Key);
                    builder.Append(": ");
                    Append(builder, entry.Value);
                    first = false;
                }

                builder.Append('}');
                break;
            case IEnumerable items:
                builder.Append('[');
                var separator = string.Empty;
                foreach (var item in items)
                {
                    builder.Append(separator);
                    Append(builder, item);
                    separator = ", ";
                }

                builder.Append(']');
                break;
            case IFormattable formattable:
                builder.Append(formattable.ToString(null, CultureInfo.InvariantCulture));
                break;
            default:
                builder.Append(value);
                break;
        }
    }

    private static Type? NullableListType(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)
            && type.GetGenericArguments()[0] is { IsValueType: true } element && Nullable.GetUnderlyingType(element) is null
            ? typeof(List<>).MakeGenericType(typeof(Nullable<>).MakeGenericType(element))
            : null;
}
