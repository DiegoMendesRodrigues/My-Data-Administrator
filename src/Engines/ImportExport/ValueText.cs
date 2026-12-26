using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Spatial;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>
/// Text of a value for the text formats: culture invariant, ISO 8601 for dates, Base64 for bytes, so that a file made on
/// a pt-BR machine reads the same anywhere (ADR-MDA-019).
/// </summary>
internal static class ValueText
{
    /// <summary>Returns the text of <paramref name="value"/>; <paramref name="warning"/> is set when the type is not one of the known ones.</summary>
    public static string Of(object value, out string? warning)
    {
        warning = null;
        switch (value)
        {
            case string s:
                return s;
            case bool b:
                return b ? "true" : "false";
            case decimal d:
                return d.ToString(CultureInfo.InvariantCulture);
            case double or float:
                return value is float f ? f.ToString("R", CultureInfo.InvariantCulture) : ((double)value).ToString("R", CultureInfo.InvariantCulture);
            case byte or sbyte or short or ushort or int or uint or long or ulong:
                return Convert.ToString(value, CultureInfo.InvariantCulture)!;
            case DateTime dt:
                return dt.ToString("O", CultureInfo.InvariantCulture);
            case DateTimeOffset dto:
                return dto.ToString("O", CultureInfo.InvariantCulture);
            case DateOnly date:
                return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            case TimeOnly time:
                return time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);
            case TimeSpan span:
                return span.ToString("c", CultureInfo.InvariantCulture);
            case Guid guid:
                return guid.ToString("D");
            case byte[] bytes:
                return Convert.ToBase64String(bytes);
            case char c:
                return c.ToString();
            case SpatialValue shape:
                // Written as text with the SRID (ADR-MDA-079): the file does not keep the binary form.
                warning = "spatial_as_text";
                return shape.ToString();
            default:
                warning = "unsupported_type";
                return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        }
    }
}
