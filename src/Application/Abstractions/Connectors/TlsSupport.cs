namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Profile option keys of the TLS settings (ADR-MDA-063). They hold a mode and file paths, never a secret.</summary>
public static class TlsOptionKeys
{
    /// <summary>One of <see cref="TlsModes"/>; absent keeps the default of the connector.</summary>
    public const string Mode = "ssl_mode";

    /// <summary>Path of the certificate (PEM) of the authority that signed the server certificate.</summary>
    public const string Ca = "ssl_ca";

    /// <summary>Path of the client certificate (PEM).</summary>
    public const string Certificate = "ssl_cert";

    /// <summary>Path of the private key (PEM, without a passphrase) of the client certificate.</summary>
    public const string Key = "ssl_key";
}

/// <summary>TLS modes, named as the database documentation names them.</summary>
public static class TlsModes
{
    /// <summary>No TLS.</summary>
    public const string Disable = "disable";

    /// <summary>TLS only when the server insists.</summary>
    public const string Allow = "allow";

    /// <summary>TLS when the server offers it, without validating the certificate.</summary>
    public const string Prefer = "prefer";

    /// <summary>TLS always, without validating the certificate.</summary>
    public const string Require = "require";

    /// <summary>TLS with the certificate chain validated, but not the host name.</summary>
    public const string VerifyCa = "verify-ca";

    /// <summary>TLS with certificate and host name validated: what "Require TLS" of the profile means.</summary>
    public const string VerifyFull = "verify-full";

    /// <summary>SQL Server strict encryption (TDS 8), validated.</summary>
    public const string Strict = "strict";

    /// <summary>Whether the mode validates the server certificate and name.</summary>
    public static bool Validates(string mode) => mode is VerifyFull or Strict;
}

/// <summary>What a connector accepts as TLS settings (ADR-MDA-063).</summary>
/// <param name="Modes">Accepted values of <see cref="TlsOptionKeys.Mode"/>.</param>
/// <param name="ClientCertificate">Whether a client certificate and its key can be sent.</param>
/// <param name="CaPinsServer">Whether <see cref="TlsOptionKeys.Ca"/> is the exact certificate of the server and not of an authority.</param>
public sealed record TlsSupport(IReadOnlyList<string> Modes, bool ClientCertificate = true, bool CaPinsServer = false)
{
    /// <summary>Off, or on with full validation: for drivers without the intermediate modes.</summary>
    public static TlsSupport OnOff { get; } = new([TlsModes.Disable, TlsModes.VerifyFull]);

    /// <summary>The keys a profile of this connector may carry.</summary>
    public IReadOnlyList<string> Keys =>
        ClientCertificate ? [TlsOptionKeys.Mode, TlsOptionKeys.Ca, TlsOptionKeys.Certificate, TlsOptionKeys.Key] : [TlsOptionKeys.Mode, TlsOptionKeys.Ca];
}
