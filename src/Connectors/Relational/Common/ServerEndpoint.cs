using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>A server address entered as <c>host</c>, <c>host:port</c> or <c>[ipv6]:port</c>.</summary>
public sealed record ServerEndpoint(string Host, int? Port)
{
    /// <summary>Parses an endpoint; hosts may not contain spaces, semicolons or quotes.</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out ServerEndpoint? endpoint)
    {
        endpoint = null;
        var value = text?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        string host;
        string? port = null;
        if (value.StartsWith('['))
        {
            var close = value.IndexOf(']', StringComparison.Ordinal);
            if (close < 2)
            {
                return false;
            }

            host = value[1..close];
            var rest = value[(close + 1)..];
            if (rest.Length > 0)
            {
                if (rest[0] != ':')
                {
                    return false;
                }

                port = rest[1..];
            }
        }
        else
        {
            var colon = value.LastIndexOf(':');
            if (colon >= 0 && value.IndexOf(':', StringComparison.Ordinal) == colon)
            {
                host = value[..colon];
                port = value[(colon + 1)..];
            }
            else
            {
                host = value;
            }
        }

        if (host.Length == 0 || host.Any(c => char.IsWhiteSpace(c) || c is ';' or '\'' or '"' or '=' or ','))
        {
            return false;
        }

        int? number = null;
        if (port is not null)
        {
            if (!int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed is < 1 or > 65535)
            {
                return false;
            }

            number = parsed;
        }

        endpoint = new ServerEndpoint(host, number);
        return true;
    }
}

/// <summary>Quoting of SQL identifiers in generated scripts.</summary>
public static class SqlIdentifier
{
    /// <summary>Quotes with double quotes (ANSI, PostgreSQL, DuckDB).</summary>
    public static string DoubleQuoted(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    /// <summary>Quotes with brackets (SQL Server).</summary>
    public static string Bracketed(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";
    }

    /// <summary>Quotes with backticks (MySQL, MariaDB).</summary>
    public static string Backticked(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return "`" + name.Replace("`", "``", StringComparison.Ordinal) + "`";
    }
}

/// <summary>Type mapper that shows the native type name reported by the server.</summary>
public sealed class NativeTypeMapper : MyDataAdministrator.Application.Abstractions.Connectors.ITypeMapper
{
    /// <inheritdoc />
    public string GetDisplayType(Type providerType, string? nativeType)
    {
        ArgumentNullException.ThrowIfNull(providerType);
        return string.IsNullOrWhiteSpace(nativeType) ? providerType.Name : nativeType;
    }

    /// <inheritdoc />
    public bool TryConvertFromProvider(object? value, Type targetType, out object? converted)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        converted = null;
        if (value is null or DBNull)
        {
            return !targetType.IsValueType || Nullable.GetUnderlyingType(targetType) is not null;
        }

        if (targetType.IsInstanceOfType(value))
        {
            converted = value;
            return true;
        }

        try
        {
            converted = Convert.ChangeType(value, Nullable.GetUnderlyingType(targetType) ?? targetType, CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            return false;
        }
    }
}
