using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>The server of a profile, checked so that its parts can be arguments of a program.</summary>
/// <param name="Host">Host name or address.</param>
/// <param name="Port">Port.</param>
/// <param name="User">User name, or <c>null</c>.</param>
/// <param name="Database">Database, or <c>null</c>.</param>
public sealed record ToolBackupTarget(string Host, int Port, string? User, string? Database)
{
    /// <summary>Reads the endpoint, user and database of <paramref name="profile"/>.</summary>
    public static Result<ToolBackupTarget> From(ConnectionProfile profile, int defaultPort)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!ServerEndpoint.TryParse(profile.Endpoint, out var endpoint) || endpoint.Host.Contains('\\', StringComparison.Ordinal)
            || !ToolArguments.IsSafe(endpoint.Host))
        {
            return ToolArguments.InvalidName("server address");
        }

        var user = string.IsNullOrWhiteSpace(profile.UserName) ? null : profile.UserName.Trim();
        var database = string.IsNullOrWhiteSpace(profile.DatabaseOrCatalog) ? null : profile.DatabaseOrCatalog.Trim();
        if (!ToolArguments.IsSafe(user))
        {
            return ToolArguments.InvalidName("user name");
        }

        return ToolArguments.IsSafe(database)
            ? new ToolBackupTarget(endpoint.Host, endpoint.Port ?? defaultPort, user, database)
            : ToolArguments.InvalidName("database");
    }
}
