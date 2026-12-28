using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Odbc;

/// <summary>
/// Builds the ODBC connection string (ADR-MDA-090). The source is the address of the profile, written <c>DSN=name</c> or
/// <c>DRIVER=name</c>; the option <c>attributes</c> carries <c>Key=Value</c> pairs separated by <c>;</c>; the password comes
/// only from the secret. The result holds the password: never log it.
/// </summary>
internal static class OdbcConnectionString
{
    /// <summary>Option holding the extra attributes of the connection.</summary>
    public const string AttributesOption = "attributes";

    /// <summary>Option naming the SQL dialect of the server behind the driver.</summary>
    public const string DialectOption = "sql_dialect";

    // Keys that would override what the form sets, or make the driver read or write a file chosen by the text.
    private static readonly string[] Reserved = ["dsn", "driver", "filedsn", "savefile", "uid", "user id", "username"];

    public static Result<string> Build(ConnectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (Source(options.Endpoint) is not var (kind, name))
        {
            return Error.Validation("odbc.source_invalid", "Choose a data source, written as DSN=name or DRIVER=name.");
        }

        var text = new StringBuilder();
        Append(text, kind, name, brace: kind == "DRIVER");
        if (!string.IsNullOrWhiteSpace(options.DatabaseOrCatalog))
        {
            Append(text, "Database", options.DatabaseOrCatalog.Trim());
        }

        if (options.ProviderOptions.TryGetValue(AttributesOption, out var attributes))
        {
            foreach (var pair in attributes.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var equals = pair.IndexOf('=', StringComparison.Ordinal);
                if (equals <= 0)
                {
                    return Error.Validation("odbc.attribute_invalid", "Write each attribute as Key=Value, separated by ';'.");
                }

                var key = pair[..equals].Trim();
                var value = pair[(equals + 1)..].Trim();
                if (Domain.Connections.ConnectionProfile.IsSensitiveOptionKey(key) || value.Contains("PWD=", StringComparison.OrdinalIgnoreCase))
                {
                    return Error.Validation("odbc.option_sensitive", "Passwords go in the password field, never in the attributes.");
                }

                if (Reserved.Contains(key, StringComparer.OrdinalIgnoreCase) || !key.All(c => char.IsLetterOrDigit(c) || c is ' ' or '_' or '.' or '-'))
                {
                    return Error.Validation("odbc.attribute_invalid", $"The attribute '{key}' is not allowed.");
                }

                Append(text, key, value);
            }
        }

        if (!string.IsNullOrWhiteSpace(options.UserName))
        {
            Append(text, "UID", options.UserName.Trim());
        }

        if (options.Secret is { IsDisposed: false } secret)
        {
            Append(text, "PWD", new string(secret.Value.Span));
        }

        return text.ToString();
    }

    /// <summary>The kind (<c>DSN</c> or <c>DRIVER</c>) and name of the source, or null when the address is neither.</summary>
    public static (string Kind, string Name)? Source(string? endpoint)
    {
        var text = endpoint?.Trim() ?? string.Empty;
        foreach (var kind in (string[])["DSN", "DRIVER"])
        {
            if (text.StartsWith(kind + "=", StringComparison.OrdinalIgnoreCase))
            {
                var name = text[(kind.Length + 1)..].Trim().TrimStart('{').TrimEnd('}');
                return name.Length == 0 || name.Any(c => char.IsControl(c) || c is ';' or '{' or '}' or '=') ? null : (kind, name);
            }
        }

        return null;
    }

    private static void Append(StringBuilder text, string key, string value, bool brace = false)
    {
        brace |= value.AsSpan().IndexOfAny("[]{}(),;?*=!@") >= 0 || value != value.Trim();
        text.Append(key).Append('=')
            .Append(brace ? "{" + value.Replace("}", "}}", StringComparison.Ordinal) + "}" : value)
            .Append(';');
    }
}
