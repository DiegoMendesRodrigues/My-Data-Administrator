using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Connections;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The SSL options of a profile agree with each other and with "Require TLS" (ADR-MDA-063).</summary>
public sealed class TlsOptionRulesTests
{
    private static readonly ConnectorDescriptor Descriptor = new(
        "pg", "PostgreSQL", "Relational", "1", ["windows"], [], Tls: new TlsSupport([TlsModes.Disable, TlsModes.Require, TlsModes.VerifyFull]));

    private static string File(string name) => Path.Combine(Path.GetTempPath(), name);

    [Theory]
    [InlineData(null, false, null)]
    [InlineData("verify-full", true, null)]
    [InlineData("require", false, null)]
    [InlineData("require", true, "connection.tls_mode_conflict")]
    [InlineData("verify-full", false, "connection.tls_mode_conflict")]
    [InlineData("allow", false, "connection.tls_mode_unsupported")]
    public void TheModeAgreesWithRequireTls(string? mode, bool requireTls, string? error)
    {
        var options = mode is null ? null : new Dictionary<string, string> { [TlsOptionKeys.Mode] = mode };

        Assert.Equal(error, ProviderOptionRules.CheckTls(Descriptor, options, requireTls)?.Code);
    }

    [Fact]
    public void Files_NeedAFullPath_APair_AndAModeThatUsesThem()
    {
        string? Check(params (string Key, string Value)[] options) =>
            ProviderOptionRules.CheckTls(Descriptor, options.ToDictionary(o => o.Key, o => o.Value), false)?.Code;

        Assert.Null(Check((TlsOptionKeys.Mode, "require"), (TlsOptionKeys.Ca, File("ca.pem"))));
        Assert.Equal("connection.tls_path_invalid", Check((TlsOptionKeys.Mode, "require"), (TlsOptionKeys.Ca, "ca.pem")));
        Assert.Equal("connection.tls_pair_required", Check((TlsOptionKeys.Mode, "require"), (TlsOptionKeys.Certificate, File("c.crt"))));
        Assert.Equal("connection.tls_files_without_tls", Check((TlsOptionKeys.Ca, File("ca.pem"))));
        Assert.Equal("connection.tls_files_without_tls", Check((TlsOptionKeys.Mode, "disable"), (TlsOptionKeys.Ca, File("ca.pem"))));
    }
}
