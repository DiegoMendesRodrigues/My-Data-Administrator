using System.Globalization;
using System.Numerics;

namespace MyDataAdministrator.Engines.Data;

/// <summary>Reading of the values the drivers give: numbers of several widths, and an order for the rest.</summary>
internal static class AggregateValues
{
    /// <summary>Decimals of an average, the same from the loaded rows and from the server.</summary>
    internal const int AverageDecimals = 6;

    /// <summary>Whether the value is a number: exact (<c>decimal</c>) or approximate (<c>double</c>).</summary>
    /// <exception cref="OverflowException">A whole number larger than a decimal holds.</exception>
    public static bool TryNumber(object value, out decimal exact, out double approximate, out bool isApproximate)
    {
        (exact, approximate, isApproximate) = (0m, 0d, false);
        switch (value)
        {
            case sbyte or byte or short or ushort or int or uint or long or ulong:
                exact = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                return true;
            case decimal d:
                exact = d;
                return true;
            case BigInteger big:
                exact = (decimal)big;
                return true;
            case float or double:
                approximate = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                isApproximate = true;
                return true;
            default:
                return false;
        }
    }

    /// <summary>The value without trailing zeros, so that 2.500000 shows as 2.5.</summary>
    public static decimal Trim(decimal value) => value / 1.000000000000000000000000000000000m;

    public static decimal Average(decimal sum, long count) =>
        Trim(Math.Round(sum / count, AverageDecimals, MidpointRounding.AwayFromZero));

    /// <summary>Order of two values that are not null; numbers of any width compare as numbers.</summary>
    /// <returns><c>null</c> when they cannot be compared.</returns>
    public static int? Compare(object left, object right)
    {
        if (TryNumber(left, out var a, out var x, out var leftApproximate) && TryNumber(right, out var b, out var y, out var rightApproximate))
        {
            return leftApproximate || rightApproximate
                ? (leftApproximate ? x : (double)a).CompareTo(rightApproximate ? y : (double)b)
                : a.CompareTo(b);
        }

        if (left is string first && right is string second)
        {
            return string.CompareOrdinal(first, second);
        }

        return left.GetType() == right.GetType() && left is IComparable comparable ? comparable.CompareTo(right) : null;
    }

    /// <summary>The value as a key of a group or of a distinct count: 1 and 1L are the same, text is exact.</summary>
    public static object? Key(object? value) => value switch
    {
        null or DBNull => null,
        byte[] bytes => "0x" + Convert.ToHexString(bytes),
        float or double => value is double d ? d : (double)(float)value,
        _ => TryNumber(value, out var exact, out _, out _) ? Trim(exact) : value,
    };
}
