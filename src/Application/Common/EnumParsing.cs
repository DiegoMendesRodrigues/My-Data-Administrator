namespace MyDataAdministrator.Application.Common;

/// <summary>Strict enum parsing for request strings.</summary>
internal static class EnumParsing
{
    /// <summary>
    /// Parses a defined enum name, ignoring case. Numeric strings are rejected so that "7" never
    /// maps to an arbitrary member.
    /// </summary>
    public static bool TryParseName<TEnum>(string? value, out TEnum result)
        where TEnum : struct, Enum
    {
        result = default;
        if (string.IsNullOrWhiteSpace(value) || !char.IsLetter(value.Trim()[0]))
        {
            return false;
        }

        return Enum.TryParse(value.Trim(), ignoreCase: true, out result) && Enum.IsDefined(result);
    }
}
