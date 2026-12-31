using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>The certificate files of a connection, read when connecting so that mistakes get a clear message (ADR-MDA-063).</summary>
public sealed class TlsMaterial
{
    private TlsMaterial(X509Certificate2Collection? authorities, X509Certificate2? clientCertificate)
    {
        Authorities = authorities;
        ClientCertificate = clientCertificate;
    }

    /// <summary>Certificates of the chosen CA file; null when the profile names none.</summary>
    public X509Certificate2Collection? Authorities { get; }

    /// <summary>Client certificate with its key; null when the profile names none.</summary>
    public X509Certificate2? ClientCertificate { get; }

    /// <summary>What is wrong with the files the options name, for a driver that reads them itself; null when nothing is.</summary>
    public static Error? Check(IReadOnlyDictionary<string, string> options)
    {
        var material = Load(options);
        if (material.IsFailure)
        {
            return material.Error;
        }

        // On Windows the key was written to a file of the user until the certificate is disposed.
        material.Value.ClientCertificate?.Dispose();
        return null;
    }

    /// <summary>Reads the files the options name.</summary>
    public static Result<TlsMaterial> Load(IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        X509Certificate2Collection? authorities = null;
        X509Certificate2? client = null;
        if (options.TryGetValue(TlsOptionKeys.Ca, out var ca))
        {
            if (!File.Exists(ca))
            {
                return Invalid("tls.ca_not_found", $"The CA certificate file '{Path.GetFileName(ca)}' was not found.");
            }

            try
            {
                authorities = [];
                authorities.ImportFromPemFile(ca);
            }
            catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
            {
                authorities = null;
            }

            if (authorities is not { Count: > 0 })
            {
                return Invalid("tls.ca_invalid", $"'{Path.GetFileName(ca)}' is not a certificate in PEM format.");
            }
        }

        options.TryGetValue(TlsOptionKeys.Certificate, out var certificate);
        options.TryGetValue(TlsOptionKeys.Key, out var key);
        if (certificate is not null && key is not null)
        {
            if (!File.Exists(certificate))
            {
                return Invalid("tls.cert_not_found", $"The client certificate file '{Path.GetFileName(certificate)}' was not found.");
            }

            if (!File.Exists(key))
            {
                return Invalid("tls.key_not_found", $"The private key file '{Path.GetFileName(key)}' was not found.");
            }

            try
            {
                var text = File.ReadAllText(key);
                if (text.Contains("ENCRYPTED", StringComparison.Ordinal))
                {
                    return Invalid("tls.key_encrypted", "The private key has a passphrase, which is not supported; use a key without one, protected by the file permissions.");
                }

                // Windows refuses a certificate with an ephemeral key in a TLS handshake, so it is imported again.
                using var pem = X509Certificate2.CreateFromPemFile(certificate, key);
                client = X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pkcs12), null);
            }
            catch (Exception ex) when (ex is CryptographicException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                return Invalid("tls.cert_invalid", "The client certificate and private key could not be read; check that both are PEM and belong together.");
            }
        }

        return new TlsMaterial(authorities, client);
    }

    /// <summary>Accepts a server certificate only when it chains to <see cref="Authorities"/> and names the server asked for.</summary>
    public RemoteCertificateValidationCallback? ValidationCallback => Authorities is not { } roots
        ? null
        : (_, certificate, chain, errors) =>
        {
            if (certificate is null || (errors & (SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateNotAvailable)) != 0)
            {
                return false;
            }

            using var custom = new X509Chain();
            custom.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            custom.ChainPolicy.CustomTrustStore.AddRange(roots);
            RefuseRevoked(custom.ChainPolicy);

            // A certificate the same authority issued for a client does not identify a server.
            custom.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
            if (chain is not null)
            {
                custom.ChainPolicy.ExtraStore.AddRange(chain.ChainPolicy.ExtraStore);
                foreach (var element in chain.ChainElements)
                {
                    custom.ChainPolicy.ExtraStore.Add(element.Certificate);
                }
            }

            using var server = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
            return custom.Build(server);
        };

    /// <summary>
    /// Validates the certificate of a server reached through a tunnel, where the driver compared it with the local address
    /// (ADR-MDA-088): the chain (system roots, or <paramref name="roots"/>), the server usage and, when asked, the real name.
    /// </summary>
    public static RemoteCertificateValidationCallback ServerNameValidator(string serverName, bool checkName, X509Certificate2Collection? roots) =>
        (_, certificate, chain, errors) =>
        {
            if (certificate is null || (errors & SslPolicyErrors.RemoteCertificateNotAvailable) != 0)
            {
                return false;
            }

            using var server = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
            using var custom = new X509Chain();
            RefuseRevoked(custom.ChainPolicy);
            if (roots is not null)
            {
                custom.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                custom.ChainPolicy.CustomTrustStore.AddRange(roots);
            }

            custom.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
            if (chain is not null)
            {
                custom.ChainPolicy.ExtraStore.AddRange(chain.ChainPolicy.ExtraStore);
                foreach (var element in chain.ChainElements)
                {
                    custom.ChainPolicy.ExtraStore.Add(element.Certificate);
                }
            }

            return custom.Build(server) && (!checkName || server.MatchesHostname(serverName));
        };

    /// <summary>
    /// A certificate its authority says is revoked is refused. Many internal authorities publish no list, or one that cannot be
    /// reached from here: not knowing does not refuse, and does not hold the connection for long.
    /// </summary>
    private static void RefuseRevoked(X509ChainPolicy policy)
    {
        policy.RevocationMode = X509RevocationMode.Online;
        policy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
        policy.UrlRetrievalTimeout = TimeSpan.FromSeconds(3);
        policy.VerificationFlags = X509VerificationFlags.IgnoreEndRevocationUnknown
            | X509VerificationFlags.IgnoreCertificateAuthorityRevocationUnknown
            | X509VerificationFlags.IgnoreRootRevocationUnknown;
    }

    private static Error Invalid(string code, string message) => Error.Validation(code, message);
}
