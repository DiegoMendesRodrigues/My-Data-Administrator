using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>Certificate files of a connection (ADR-MDA-063).</summary>
public sealed class TlsSettingsTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("mda-tls-");

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public void TheChosenAuthority_IsTheOnlyOneTrusted_AndTheNameStillCounts()
    {
        using var authority = Authority("CN=Test CA");
        using var other = Authority("CN=Other CA");
        using var server = Signed(authority, "CN=db.example.com");
        var tls = TlsMaterial.Load(Options((TlsOptionKeys.Ca, Write("ca.pem", authority.ExportCertificatePem()))));

        var validate = tls.Value.ValidationCallback!;

        Assert.True(validate(this, server, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(validate(this, server, null, SslPolicyErrors.RemoteCertificateNameMismatch));
        using var stranger = Signed(other, "CN=db.example.com");
        Assert.False(validate(this, stranger, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Theory]
    [InlineData("1.3.6.1.5.5.7.3.1", true)]
    [InlineData("1.3.6.1.5.5.7.3.2", false)]
    public void ACertificateIssuedForAClient_DoesNotIdentifyAServer(string purpose, bool accepted)
    {
        using var authority = Authority("CN=Test CA");
        using var server = Signed(authority, "CN=db.example.com", purpose);
        var tls = TlsMaterial.Load(Options((TlsOptionKeys.Ca, Write("ca.pem", authority.ExportCertificatePem()))));

        Assert.Equal(accepted, tls.Value.ValidationCallback!(this, server, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Fact]
    public void AClientCertificateAndKey_AreRead_AndMistakesAreNamed()
    {
        using var authority = Authority("CN=Test CA");
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=client", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var client = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var certificate = Write("client.crt", client.ExportCertificatePem());
        var good = Write("client.key", key.ExportPkcs8PrivateKeyPem());
        var locked = Write("locked.key", key.ExportEncryptedPkcs8PrivateKeyPem("x", new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000)));
        using var another = RSA.Create(2048);
        var wrong = Write("wrong.key", another.ExportPkcs8PrivateKeyPem());

        Assert.True(Load(certificate, good).Value.ClientCertificate!.HasPrivateKey);
        Assert.Null(TlsMaterial.Check(Options((TlsOptionKeys.Certificate, certificate), (TlsOptionKeys.Key, good))));
        Assert.Equal("tls.key_encrypted", TlsMaterial.Check(Options((TlsOptionKeys.Certificate, certificate), (TlsOptionKeys.Key, locked)))!.Code);
        Assert.Equal("tls.key_encrypted", Load(certificate, locked).Error!.Code);
        Assert.Equal("tls.cert_invalid", Load(certificate, wrong).Error!.Code);
        Assert.Equal("tls.key_not_found", Load(certificate, Path.Combine(_folder.FullName, "none.key")).Error!.Code);
        Assert.Equal("tls.ca_invalid", TlsMaterial.Load(Options((TlsOptionKeys.Ca, Write("bad.pem", "not a certificate")))).Error!.Code);
    }

    private BuildingBlocks.Result<TlsMaterial> Load(string certificate, string key) =>
        TlsMaterial.Load(Options((TlsOptionKeys.Certificate, certificate), (TlsOptionKeys.Key, key)));

    private static Dictionary<string, string> Options(params (string Key, string Value)[] options) => options.ToDictionary(o => o.Key, o => o.Value);

    private string Write(string name, string text)
    {
        var path = Path.Combine(_folder.FullName, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static X509Certificate2 Authority(string name)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(2));
    }

    private static X509Certificate2 Signed(X509Certificate2 authority, string name, string? purpose = null, string? list = null)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        if (purpose is not null)
        {
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(purpose)], false));
        }

        if (list is not null)
        {
            request.CertificateExtensions.Add(CertificateRevocationListBuilder.BuildCrlDistributionPointExtension([list]));
        }

        var serial = RandomNumberGenerator.GetBytes(8);
        serial[0] = 1;
        return request.Create(authority, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1), serial);
    }

    [Fact]
    public void ARevokedCertificate_IsRefused_AndAListThatCannotBeReachedDoesNotRefuse()
    {
        using var authority = Authority("CN=Test CA " + Guid.NewGuid().ToString("N"));
        using var listener = new HttpListener();
        var address = $"http://localhost:{FreePort()}/{Guid.NewGuid():N}/";
        listener.Prefixes.Add(address);
        using var revoked = Signed(authority, "CN=db.example.com", list: address + "ca.crl");
        using var good = Signed(authority, "CN=db.example.com", list: address + "ca.crl");
        using var unreachable = Signed(authority, "CN=db.example.com", list: $"http://localhost:{FreePort()}/ca.crl");
        var builder = new CertificateRevocationListBuilder();
        builder.AddEntry(revoked);
        var list = builder.Build(authority, 1, DateTimeOffset.UtcNow.AddHours(1), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        listener.Start();
        _ = Task.Run(
            async () =>
        {
            try
            {
                while (true)
                {
                    var context = await listener.GetContextAsync();
                    context.Response.ContentType = "application/pkix-crl";
                    context.Response.Close(list, willBlock: true);
                }
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                // The test ended.
            }
        },
            TestContext.Current.CancellationToken);
        var tls = TlsMaterial.Load(Options((TlsOptionKeys.Ca, Write("ca.pem", authority.ExportCertificatePem())))).Value;
        var tunnel = TlsMaterial.ServerNameValidator("db.example.com", checkName: false, tls.Authorities);

        Assert.False(tls.ValidationCallback!(this, revoked, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(tunnel(this, revoked, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.True(tls.ValidationCallback!(this, good, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.True(tls.ValidationCallback!(this, unreachable, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    private static int FreePort()
    {
        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        return ((IPEndPoint)socket.LocalEndpoint).Port;
    }
}
