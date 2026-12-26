using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>
/// SQL literals of the relational dialects, for INSERT scripts (ADR-MDA-019). Culture invariant, so that a
/// script made on a pt-BR machine runs anywhere; values the dialect cannot hold without loss are reported.
/// </summary>
public sealed class SqlLiteralFormatter(BrowseDialect dialect) : ISqlLiteralFormatter
{
    /// <inheritdoc />
    public string QuoteIdentifier(string name) => dialect.Quote(name);

    /// <inheritdoc />
    public string? QuoteObject(string objectId) =>
        RelationalObjectId.TryParse(objectId, out var id)
        && id.Kind is DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView
            ? string.Join('.', id.Parts.Select(dialect.Quote))
            : null;

    /// <inheritdoc />
    public string FormatLiteral(object? value, out string? warning)
    {
        warning = null;
        switch (value)
        {
            case null or DBNull:
                return "NULL";
            case string text:
                return Text(text);
            case char c:
                return Text(c.ToString());
            case bool b:
                return dialect.BooleanAsInteger ? (b ? "1" : "0") : (b ? "TRUE" : "FALSE");
            case byte or sbyte or short or ushort or int or uint or long or ulong:
                return Convert.ToString(value, CultureInfo.InvariantCulture)!;
            case decimal d:
                return d.ToString(CultureInfo.InvariantCulture);
            case double or float:
                var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsNaN(number) || double.IsInfinity(number))
                {
                    warning = "non_finite_number";
                    return "NULL";
                }

                return value is float f ? f.ToString("R", CultureInfo.InvariantCulture) : number.ToString("R", CultureInfo.InvariantCulture);
            case DateTime dt when dialect.TypedDateLiterals:
                return "TIMESTAMP '" + dt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFF", CultureInfo.InvariantCulture) + "'";
            case DateTime dt:
                return "'" + dt.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture) + "'";
            case DateTimeOffset dto when dialect.TypedDateLiterals && dialect.OffsetInDateTime:
                return "TIMESTAMP '" + dto.ToString("yyyy-MM-dd HH:mm:ss.FFFFFF zzz", CultureInfo.InvariantCulture) + "'";
            case DateTimeOffset dto when dialect.TypedDateLiterals:
                warning = "offset_converted_to_utc";
                return "TIMESTAMP '" + dto.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.FFFFFF", CultureInfo.InvariantCulture) + "'";
            case DateTimeOffset dto:
                if (dialect.OffsetInDateTime)
                {
                    return "'" + dto.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture) + "'";
                }

                warning = "offset_converted_to_utc";
                return "'" + dto.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture) + "'";
            case DateOnly date when dialect.TypedDateLiterals:
                return "DATE '" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "'";
            case DateOnly date:
                return "'" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "'";
            case TimeOnly time:
                return "'" + time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture) + "'";
            case TimeSpan span:
                return "'" + span.ToString("c", CultureInfo.InvariantCulture) + "'";
            case Guid guid:
                return "'" + guid.ToString("D") + "'";
            case byte[] bytes:
                return Bytes(bytes);
            case SpatialValue shape:
                warning = "spatial_as_text";
                return Text(shape.ToString());
            default:
                warning = "unsupported_type";
                return Text(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
        }
    }

    private string Text(string text)
    {
        var builder = new StringBuilder(text.Length + 4).Append(dialect.StringPrefix).Append('\'');
        foreach (var ch in text)
        {
            if (ch == '\'' || (ch == '\\' && dialect.BackslashEscapes))
            {
                builder.Append(ch);
            }

            builder.Append(ch);
        }

        return builder.Append('\'').ToString();
    }

    private string Bytes(byte[] bytes)
    {
        var hex = Convert.ToHexString(bytes);
        return dialect.Bytes switch
        {
            BytesLiteralStyle.Hex0x => bytes.Length == 0 ? "0x" : "0x" + hex,
            BytesLiteralStyle.PostgresBytea => "'\\x" + hex + "'::bytea",
            BytesLiteralStyle.DuckDbBlob => "'\\x" + hex + "'::BLOB",
            BytesLiteralStyle.OracleRaw => "HEXTORAW('" + hex + "')",
            _ => "X'" + hex + "'",
        };
    }
}
