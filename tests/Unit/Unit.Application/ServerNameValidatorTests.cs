using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Full TLS verification through a tunnel checks the real name of the server, never the local address (ADR-MDA-088).</summary>
public sealed class ServerNameValidatorTests
{
    private static X509Certificate2 Certificate(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(name);
        request.CertificateExtensions.Add(names.Build());
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    }

    [Theory]
    [InlineData("db.internal", true, true)]
    [InlineData("other.internal", true, false)]
    [InlineData("other.internal", false, true)]
    public void ChecksTheChainAlways_AndTheNameWhenAsked(string expected, bool checkName, bool accepted)
    {
        using var certificate = Certificate("db.internal");
        var validate = TlsMaterial.ServerNameValidator(expected, checkName, [certificate]);

        Assert.Equal(accepted, validate(this, certificate, null, SslPolicyErrors.RemoteCertificateNameMismatch));
    }

    [Fact]
    public void RefusesAnUntrustedChain()
    {
        using var certificate = Certificate("db.internal");
        using var other = Certificate("authority");

        Assert.False(TlsMaterial.ServerNameValidator("db.internal", true, [other])(this, certificate, null, SslPolicyErrors.None));
        Assert.False(TlsMaterial.ServerNameValidator("db.internal", true, null)(this, certificate, null, SslPolicyErrors.None));
    }
}
