using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Connections;

/// <summary>Checks the options of a profile against what its connector declares (ADR-MDA-028): only declared keys are accepted.</summary>
internal static class ProviderOptionRules
{
    /// <summary>
    /// A cloud identity (token) needs a connector that declares it and TLS on: the token is a credential and must not cross the
    /// network in clear (ADR-MDA-031).
    /// </summary>
    public static Error? CheckAuthentication(ConnectorDescriptor descriptor, AuthenticationKind authentication, bool requireTls)
    {
        if (authentication is not (AuthenticationKind.ExternalIdentity or AuthenticationKind.Token))
        {
            return null;
        }

        if (!descriptor.SupportedAuthenticationKinds.Contains(authentication.ToString(), StringComparer.Ordinal))
        {
            return Error.Validation("connection.authentication_unsupported", $"The connector '{descriptor.Id}' does not accept {authentication}.");
        }

        return requireTls
            ? null
            : Error.Validation("connection.identity_requires_tls", "A cloud identity needs TLS: turn on 'Require TLS'.");
    }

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
