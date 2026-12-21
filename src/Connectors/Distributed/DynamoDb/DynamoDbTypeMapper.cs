using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>DynamoDB type names for display; values reach the grid already converted.</summary>
internal sealed class DynamoDbTypeMapper : ITypeMapper
{
    public string GetDisplayType(Type providerType, string? nativeType)
    {
        ArgumentNullException.ThrowIfNull(providerType);
        return !string.IsNullOrWhiteSpace(nativeType) ? nativeType
            : providerType == typeof(long) ? "int64"
            : providerType == typeof(double) ? "double"
            : providerType == typeof(string) ? "string"
            : providerType == typeof(bool) ? "bool"
            : providerType == typeof(DateTime) ? "date"
            : providerType.Name;
    }

    public bool TryConvertFromProvider(object? value, Type targetType, out object? converted)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        if (value is null)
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
            converted = Convert.ChangeType(value, target, System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            converted = null;
            return false;
        }
    }
}
