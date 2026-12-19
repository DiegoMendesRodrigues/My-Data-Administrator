using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>SQLite storage classes (INTEGER, REAL, TEXT, BLOB) to CLR types and back.</summary>
internal sealed class SqliteTypeMapper : ITypeMapper
{
    public string GetDisplayType(Type providerType, string? nativeType)
    {
        ArgumentNullException.ThrowIfNull(providerType);
        if (!string.IsNullOrWhiteSpace(nativeType))
        {
            return nativeType;
        }

        return providerType == typeof(long) ? "INTEGER"
            : providerType == typeof(double) ? "REAL"
            : providerType == typeof(string) ? "TEXT"
            : providerType == typeof(byte[]) ? "BLOB"
            : providerType.Name;
    }

    public bool TryConvertFromProvider(object? value, Type targetType, out object? converted)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        if (value is null or DBNull)
        {
            converted = null;
            return !targetType.IsValueType || Nullable.GetUnderlyingType(targetType) is not null;
        }

        var target = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (target.IsInstanceOfType(value))
        {
            converted = value;
            return true;
        }

        try
        {
            converted = target == typeof(Guid) && value is string text ? Guid.Parse(text)
                : target == typeof(DateTimeOffset) && value is string iso ? DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture)
                : Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            converted = null;
            return false;
        }
    }
}
