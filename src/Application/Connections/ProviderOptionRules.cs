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
            : Error.Validation("connection.identity_requires_tls", "A cloud identity needs validated TLS: choose the SSL mode 'verify-full' (or turn on 'Require TLS').");
    }

    /// <summary>The error for the first key the connector does not declare, or <c>null</c> when every key is allowed.</summary>
    public static Error? Check(ConnectorDescriptor descriptor, IReadOnlyDictionary<string, string>? options)
    {
        if (options is null || options.Count == 0)
        {
            return null;
        }

        string[] allowed = [.. descriptor.ProviderOptionKeys ?? [], .. descriptor.Tls?.Keys ?? []];
        foreach (var key in options.Keys)
        {
            if (!allowed.Contains(key.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                return Error.Validation("connection.option_unknown", $"The connector '{descriptor.Id}' has no option '{key}'.");
            }
        }

        return null;
    }

    /// <summary>
    /// The TLS options must agree with each other and with "Require TLS", which means <c>verify-full</c> (ADR-MDA-063). Only the
    /// shape is checked here; the files are read when connecting.
    /// </summary>
    public static Error? CheckTls(ConnectorDescriptor descriptor, IReadOnlyDictionary<string, string>? options, bool requireTls)
    {
        var given = new Dictionary<string, string>(options ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
        var mode = given.GetValueOrDefault(TlsOptionKeys.Mode)?.Trim();
        var ca = given.ContainsKey(TlsOptionKeys.Ca);
        var certificate = given.ContainsKey(TlsOptionKeys.Certificate);
        var key = given.ContainsKey(TlsOptionKeys.Key);
        if (mode is null && !ca && !certificate && !key)
        {
            return null;
        }

        if (descriptor.Tls is not { } tls)
        {
            return null;
        }

        if (mode is not null)
        {
            if (!tls.Modes.Contains(mode, StringComparer.Ordinal))
            {
                return Error.Validation("connection.tls_mode_unsupported", $"The connector '{descriptor.Id}' has no SSL mode '{mode}'.");
            }

            if (TlsModes.Validates(mode) != requireTls)
            {
                return Error.Validation("connection.tls_mode_conflict", $"The SSL mode '{mode}' does not agree with 'Require TLS'.");
            }
        }

        foreach (var name in new[] { TlsOptionKeys.Ca, TlsOptionKeys.Certificate, TlsOptionKeys.Key })
        {
            if (given.TryGetValue(name, out var path) && !Path.IsPathFullyQualified(path.Trim()))
            {
                return Error.Validation("connection.tls_path_invalid", "Choose the certificate files with their full path.");
            }
        }

        if (certificate != key)
        {
            return Error.Validation("connection.tls_pair_required", "The client certificate and the private key go together.");
        }

        var usesTls = requireTls || (mode is not null && mode != TlsModes.Disable);
        if ((ca || certificate) && (!usesTls || (ca && tls.CaPinsServer && !requireTls)))
        {
            return Error.Validation("connection.tls_files_without_tls", "Choose an SSL mode that uses the certificate files.");
        }

        return null;
    }
}
