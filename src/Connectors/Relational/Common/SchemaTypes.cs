using System.Globalization;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>A native type read as a portable one; <see cref="Type"/> is <c>null</c> when there is no equivalent (RN-MDA-012).</summary>
/// <param name="Type">Portable type.</param>
/// <param name="Length">Text or binary length, when fixed.</param>
/// <param name="Precision">Decimal precision.</param>
/// <param name="Scale">Decimal scale.</param>
public readonly record struct PortableTypeInfo(AdminColumnType? Type, int? Length, int? Precision, int? Scale);

/// <summary>
/// Maps the native type names of the relational dialects to <see cref="AdminColumnType"/> (ADR-MDA-025). The
/// native type stays the source of truth; this is only the bridge used between different dialects.
/// </summary>
public static class SchemaTypes
{
    private static string LeadingDigits(string text) => new(text.TakeWhile(char.IsAsciiDigit).ToArray());

    /// <summary>The column of a snapshot, with the portable type its native one maps to.</summary>
    /// <param name="name">Name.</param>
    /// <param name="nativeType">Type as the server writes it.</param>
    /// <param name="nullable">Whether it accepts null.</param>
    /// <param name="defaultExpression">Default, or null.</param>
    /// <param name="identity">Whether the server generates the value.</param>
    public static SchemaColumn Column(string name, string nativeType, bool nullable, string? defaultExpression, bool identity)
    {
        var portable = Map(nativeType);
        return new SchemaColumn(
            name, nativeType, portable.Type, portable.Length, portable.Precision, portable.Scale, nullable, defaultExpression, identity);
    }

    /// <summary>Reads a type such as <c>character varying(50)</c>, <c>numeric(10,2)</c> or <c>timestamp(6) with time zone</c>.</summary>
    public static PortableTypeInfo Map(string? nativeType)
    {
        if (string.IsNullOrWhiteSpace(nativeType))
        {
            return default;
        }

        var text = nativeType.Trim().ToLowerInvariant();
        var open = text.IndexOf('(', StringComparison.Ordinal);
        var close = text.IndexOf(')', StringComparison.Ordinal);
        string[] args = [];
        var name = text;
        if (open >= 0 && close > open)
        {
            args = text[(open + 1)..close].Split(',', StringSplitOptions.TrimEntries);
            name = (text[..open] + text[(close + 1)..]).Trim();
        }

        name = string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (name.EndsWith("[]", StringComparison.Ordinal) || name.StartsWith('_'))
        {
            return default;
        }

        // MySQL and MariaDB unsigned types go to the next portable type that holds every value.
        if (name.EndsWith(" zerofill", StringComparison.Ordinal))
        {
            name = name[..^" zerofill".Length];
        }

        if (name.EndsWith(" unsigned", StringComparison.Ordinal))
        {
            return name[..^" unsigned".Length] switch
            {
                "tinyint" or "smallint" or "mediumint" => new(AdminColumnType.Integer, null, null, null),
                "int" or "integer" => new(AdminColumnType.BigInteger, null, null, null),
                "bigint" => new(AdminColumnType.Decimal, null, 20, 0),
                "decimal" or "numeric" => new(AdminColumnType.Decimal, null, args.Length > 0 && int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var p) ? p : null,
                    args.Length > 1 && int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : 0),
                "float" or "double" => new(AdminColumnType.Double, null, null, null),
                _ => default,
            };
        }

        int? first = args.Length > 0 && int.TryParse(LeadingDigits(args[0]), NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? a : null;
        int? second = args.Length > 1 && int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var b) ? b : null;
        return name switch
        {
            "int" or "integer" or "int4" or "smallint" or "int2" or "tinyint" or "mediumint" or "serial" or "smallserial" => new(AdminColumnType.Integer, null, null, null),
            "bigint" or "int8" or "bigserial" => new(AdminColumnType.BigInteger, null, null, null),
            "numeric" or "decimal" or "number" => new(AdminColumnType.Decimal, null, first, first is null ? null : second ?? 0),
            "real" or "float" or "float4" or "float8" or "double" or "double precision" or "binary_double" or "binary_float" => new(AdminColumnType.Double, null, null, null),
            "blob sub_type text" or "blob sub_type 1" or "varchar" or "character varying" or "nvarchar" or "char" or "character" or "nchar" or "bpchar" or "varchar2" or "nvarchar2"
                or "text" or "ntext" or "clob" or "nclob" or "long" or "string" or "tinytext" or "mediumtext" or "longtext" => new(AdminColumnType.Text, first, null, null),
            "boolean" or "bool" or "bit" => new(AdminColumnType.Boolean, null, null, null),
            "date" => new(AdminColumnType.Date, null, null, null),
            "timestamp" or "timestamp without time zone" or "datetime" or "datetime2" or "smalldatetime" => new(AdminColumnType.DateTime, null, null, null),
            "timestamptz" or "timestamp with time zone" or "timestamp with local time zone" or "datetimeoffset" => new(AdminColumnType.DateTimeOffset, null, null, null),
            "uuid" or "uniqueidentifier" => new(AdminColumnType.Guid, null, null, null),
            "blob sub_type binary" or "blob sub_type 0" or "bytea" or "blob" or "binary" or "varbinary" or "raw" or "long raw" or "image" or "tinyblob" or "mediumblob" or "longblob" => new(AdminColumnType.Binary, first, null, null),
            _ => default,
        };
    }

    /// <summary>The default expression as the catalog keeps it, without the spaces around it; null when there is none.</summary>
    public static string? CleanDefault(string? text)
    {
        var value = text?.Trim();
        return string.IsNullOrEmpty(value) || value.Equals("NULL", StringComparison.OrdinalIgnoreCase) ? null : value;
    }
}
