using System.Globalization;
using System.Text.Json;
using Amazon.DynamoDBv2.Model;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>Conversion between DynamoDB attribute values and what the grid shows or a filter sends.</summary>
internal static class DynamoDbValues
{
    /// <summary>A value for the grid: scalars as they are, numbers as <see cref="decimal"/> when they fit (else text), the rest as JSON.</summary>
    public static object? ToDisplay(AttributeValue value)
    {
        if (value.NULL == true)
        {
            return null;
        }

        if (value.S is not null)
        {
            return value.S;
        }

        if (value.N is not null)
        {
            return decimal.TryParse(value.N, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : value.N;
        }

        if (value.IsBOOLSet)
        {
            return value.BOOL;
        }

        if (value.B is not null)
        {
            return Convert.ToHexString(value.B.ToArray());
        }

        return JsonSerializer.Serialize(ToJson(value));
    }

    /// <summary>The JSON shape of a nested value (sets and lists as arrays, maps as objects, binary as hexadecimal).</summary>
    public static object? ToJson(AttributeValue value)
    {
        if (value.NULL == true)
        {
            return null;
        }

        if (value.S is not null)
        {
            return value.S;
        }

        if (value.N is not null)
        {
            return decimal.TryParse(value.N, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : value.N;
        }

        if (value.IsBOOLSet)
        {
            return value.BOOL;
        }

        if (value.B is not null)
        {
            return Convert.ToHexString(value.B.ToArray());
        }

        if (value.SS is { Count: > 0 })
        {
            return value.SS;
        }

        if (value.NS is { Count: > 0 })
        {
            return value.NS.Select(n => decimal.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? (object)d : n).ToList();
        }

        if (value.BS is { Count: > 0 })
        {
            return value.BS.Select(b => Convert.ToHexString(b.ToArray())).ToList();
        }

        if (value.IsLSet)
        {
            return value.L.Select(ToJson).ToList();
        }

        if (value.IsMSet)
        {
            return value.M.ToDictionary(p => p.Key, p => ToJson(p.Value));
        }

        return null;
    }

    /// <summary>The attribute a typed filter value is sent as.</summary>
    public static AttributeValue FromParameter(object? value) => value switch
    {
        null => new AttributeValue { NULL = true },
        bool b => new AttributeValue { BOOL = b },
        sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal
            => new AttributeValue { N = Convert.ToString(value, CultureInfo.InvariantCulture) },
        DateTime time => new AttributeValue { S = time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) },
        DateTimeOffset time => new AttributeValue { S = time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) },
        _ => new AttributeValue { S = Convert.ToString(value, CultureInfo.InvariantCulture) },
    };

    /// <summary>The column type name for display.</summary>
    public static string TypeName(AttributeValue value) =>
        value.NULL == true ? "null"
        : value.S is not null ? "S"
        : value.N is not null ? "N"
        : value.IsBOOLSet ? "BOOL"
        : value.B is not null ? "B"
        : value.SS is { Count: > 0 } ? "SS"
        : value.NS is { Count: > 0 } ? "NS"
        : value.BS is { Count: > 0 } ? "BS"
        : value.IsLSet ? "L"
        : value.IsMSet ? "M"
        : "null";
}
