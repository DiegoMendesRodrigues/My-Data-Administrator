using System.Globalization;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>A server address entered as <c>host[:port]</c>, never a URL and never with a user or password.</summary>
public static class HostAddress
{
    /// <summary>Splits and checks <paramref name="text"/>; <paramref name="port"/> is <paramref name="defaultPort"/> when it names none.</summary>
    public static bool TryParse(string text, int defaultPort, out string host, out int port)
    {
        ArgumentNullException.ThrowIfNull(text);
        host = text;
        port = defaultPort;
        if (text.Contains('/', StringComparison.Ordinal) || text.Contains('@', StringComparison.Ordinal))
        {
            return false;
        }

        var colon = text.LastIndexOf(':');
        if (colon >= 0)
        {
            host = text[..colon];
            if (!int.TryParse(text[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535)
            {
                return false;
            }
        }

        return host.Length > 0 && Uri.CheckHostName(host) != UriHostNameType.Unknown;
    }
}
