using NetArchTest.Rules;
using static MyDataAdministrator.Architecture.Tests.ProductionAssemblies;

namespace MyDataAdministrator.Architecture.Tests;

/// <summary>Who may use the SSH library (ADR-MDA-088).</summary>
public sealed class NetworkRuleTests
{
    [Fact]
    public void OnlyNetworkingUsesTheSshLibrary()
    {
        var result = Types.InAssemblies(All.Where(a => a != NetworkingAssembly))
            .ShouldNot().HaveDependencyOnAny("Renci.SshNet", "Org.BouncyCastle").GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Networking_TransfersNoFilesAndStartsNoProgram()
    {
        // The file transfer clients of the library had vulnerabilities and nothing here needs them.
        var result = Types.InAssembly(NetworkingAssembly)
            .ShouldNot().HaveDependencyOnAny("Renci.SshNet.ScpClient", "Renci.SshNet.SftpClient", "System.Diagnostics.Process").GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }
}
