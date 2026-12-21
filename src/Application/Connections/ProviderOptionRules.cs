using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Connections;

/// <summary>Checks the options of a profile against what its connector declares (ADR-MDA-028): only declared keys are accepted.</summary>
internal static class ProviderOptionRules
{
    /// <summary>The error for the first key the connector does not declare, or <c>null</c> when every key is allowed.</summary>
    public static Error? Check(ConnectorDescriptor descriptor, IReadOnlyDictionary<string, string>? options)
    {
        if (options is null || options.Count == 0)
        {
            return null;
        }

        var allowed = descriptor.ProviderOptionKeys ?? [];
        foreach (var key in options.Keys)
        {
            if (!allowed.Contains(key.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                return Error.Validation("connection.option_unknown", $"The connector '{descriptor.Id}' has no option '{key}'.");
            }
        }

        return null;
    }
}
