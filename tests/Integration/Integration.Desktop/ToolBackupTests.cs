using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Firebird;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.Connectors.Redis;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.ExternalTools;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>Backup by the vendor's programs (ADR-MDA-059): the arguments, and the process that receives them.</summary>
public sealed class ToolBackupTests
{
    private static ConnectionProfile Profile(string endpoint = "db.example:1234", string? database = "vendas", bool tls = false) =>
        ConnectionProfile.Create(
            "c", new ConnectorId("x"), EnvironmentKind.Test, AuthenticationKind.UsernamePassword, endpoint, database, "ana",
            null, false, tls, 30, DateTimeOffset.UnixEpoch).Value;

    private static IDatabaseConnector[] WithProgram() =>
    [
        new PostgreSqlConnector(TimeProvider.System), new MySqlServerConnector(TimeProvider.System), new MariaDbConnector(TimeProvider.System),
        new FirebirdConnector(TimeProvider.System), new MongoDbConnector(TimeProvider.System), new RedisConnector(TimeProvider.System),
    ];

    [Fact]
    public void NoArgumentOrVariable_EverHoldsAPassword_AndTheUserChoiceOfTlsIsKept()
    {
        foreach (var connector in WithProgram())
        {
            var provider = connector.ToolBackup!;
            var built = provider.Build(Profile(), false, "/b/x").Value;

            Assert.DoesNotContain(built.Run.Arguments, a => a.Contains("password=", StringComparison.OrdinalIgnoreCase) && !a.Contains("no-password", StringComparison.Ordinal));
            Assert.DoesNotContain(built.Run.Environment.Keys, k => k is "PGPASSWORD" or "MYSQL_PWD" or "ISC_PASSWORD" or "REDISCLI_AUTH");
            Assert.Contains(built.Run.Arguments.Concat(built.Run.Environment.Values), v => v.Contains("/b/x", StringComparison.Ordinal) || v == "db.example");

            // A profile that requires encryption either asks the program for it or has no backup at all.
            var secure = provider.Build(Profile(tls: true), false, "/b/x");
            Assert.True(secure.IsFailure || secure.Value.Run.Arguments.Concat(secure.Value.Run.Environment.Values)
                .Any(v => v.Contains("ssl", StringComparison.OrdinalIgnoreCase) || v.Contains("tls", StringComparison.OrdinalIgnoreCase) || v == "verify-full"));
        }
    }

    [Theory]
    [InlineData("-h", "vendas")]
    [InlineData("db.example", "--help")]
    public void NamesThatReadAsOptions_AreRefused(string endpoint, string database)
    {
        foreach (var connector in WithProgram().Where(c => c is not RedisConnector))
        {
            Assert.True(connector.ToolBackup!.Build(Profile(endpoint, database), false, "/b/x").IsFailure);
        }
    }

    [Fact]
    public void MySqlRestore_StaysInTheDatabase_AndRefusesClientCommandsOfTheFile()
    {
        var mysql = new MySqlServerConnector(TimeProvider.System).ToolBackup!.Build(Profile(), true, "/b/x.sql").Value.Run;
        var mariadb = new MariaDbConnector(TimeProvider.System).ToolBackup!.Build(Profile(), true, "/b/x.sql").Value.Run;

        Assert.Contains("--binary-mode", mysql.Arguments);
        Assert.Contains("--sandbox", mariadb.Arguments);
        Assert.DoesNotContain("--one-database", mysql.Arguments);
        Assert.Contains("--database=vendas", mariadb.Arguments);
        Assert.Equal("/b/x.sql", mysql.InputFile);
    }

    [Fact]
    public void ConnectorsThatOnlyRead_HaveNoRestore()
    {
        Assert.False(new MongoDbConnector(TimeProvider.System).ToolBackup!.CanRestore);
        Assert.False(new RedisConnector(TimeProvider.System).ToolBackup!.CanRestore);
    }

    [Fact]
    public void Programs_AreOnlyTakenFromAbsoluteFolders_TheChosenOneFirst()
    {
        static bool Exists(string path) => true;

        Assert.Equal("/opt/x/pg_dump", ExternalToolRunner.Find(["pg_dump"], "/opt/x", "bin:/usr/bin", Exists, windows: false));
        Assert.Equal("/usr/bin/pg_dump", ExternalToolRunner.Find(["pg_dump"], "tools", "bin:/usr/bin", Exists, windows: false));
        Assert.Equal(@"C:\t\mysqldump.exe", ExternalToolRunner.Find(["mysqldump"], null, @".;C:\t", Exists, windows: true));
        Assert.Null(ExternalToolRunner.Find(["pg_dump"], null, "bin:.", Exists, windows: false));
    }

    [Fact]
    public async Task Process_GetsThePasswordInTheEnvironment_HidesItInTheOutput_AndLeavesNoSecretFile()
    {
        var folder = Directory.CreateTempSubdirectory("mda-tools-");
        try
        {
            var runner = new ExternalToolRunner(folder.FullName);
            var windows = OperatingSystem.IsWindows();
            var shell = windows ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : "/bin/sh";
            string[] arguments = windows ? ["/c", "echo %MDA_PW% 1>&2 & exit 3"] : ["-c", "echo $MDA_PW >&2; exit 3"];
            var invocation = new ToolInvocation(arguments, new Dictionary<string, string>(), PasswordVariable: "MDA_PW");

            var run = (await runner.RunAsync(shell, invocation, "s3gr3do".AsMemory(), TestContext.Current.CancellationToken)).Value;
            await runner.RunAsync(shell, invocation with { SecretFile = ToolSecretFile.MySqlOptions }, "s3gr3do".AsMemory(), TestContext.Current.CancellationToken);

            Assert.Equal(3, run.ExitCode);
            Assert.Equal("***", run.ErrorTail);
            Assert.Empty(folder.GetFiles());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // A program that reads its standard input would wait for ever for a file that nobody could open.
    [Fact]
    public async Task ABackupFileThatCannotBeRead_IsAnError_AndTheProgramNeverWaits()
    {
        var folder = Directory.CreateTempSubdirectory("mda-tools-");
        try
        {
            var runner = new ExternalToolRunner(folder.FullName);
            var windows = OperatingSystem.IsWindows();
            var program = windows ? Path.Combine(Environment.SystemDirectory, "sort.exe") : "/bin/cat";
            var invocation = new ToolInvocation(
                [], new Dictionary<string, string>(), SecretFile: ToolSecretFile.None, InputFile: Path.Combine(folder.FullName, "missing.sql"));

            var run = await runner.RunAsync(program, invocation, default, TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            Assert.Equal("backup.tool_io_failed", run.Error!.Code);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Process_GetsTheRootCertificatesInAFile_RemovedAfterTheRun()
    {
        var folder = Directory.CreateTempSubdirectory("mda-tools-");
        try
        {
            var runner = new ExternalToolRunner(folder.FullName);
            var windows = OperatingSystem.IsWindows();
            var shell = windows ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : "/bin/sh";
            string[] arguments = windows
                ? ["/c", "findstr BEGIN %MDA_CA% >nul && echo found 1>&2 & exit 3"]
                : ["-c", "grep -q 'BEGIN CERTIFICATE' \"$MDA_CA\" && echo found >&2; exit 3"];
            var invocation = new ToolInvocation(arguments, new Dictionary<string, string>(), CertificatesVariable: "MDA_CA");

            var run = (await runner.RunAsync(shell, invocation, default, TestContext.Current.CancellationToken)).Value;

            Assert.Contains("found", run.ErrorTail, StringComparison.Ordinal);
            Assert.Empty(folder.GetFiles());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void ThroughATunnel_TheProgramGoesToTheLocalEnd_OrThereIsNoBackup()
    {
        var route = NetworkRoute.Create(NetworkRouteKind.Ssh, "bastion", 22, "deploy", SshAuthKind.Password, null, null, null).Value;
        var profile = ConnectionProfile.Create(
            "c", new ConnectorId("x"), EnvironmentKind.Test, AuthenticationKind.UsernamePassword, "db.example:1234", "vendas", "ana",
            null, false, false, 30, DateTimeOffset.UnixEpoch, route: route).Value;
        var tunnel = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 40123);

        foreach (var connector in WithProgram())
        {
            var built = connector.ToolBackup!.Build(profile, false, "/b/x", tunnel);
            if (connector is MongoDbConnector)
            {
                Assert.Equal("backup.route_unsupported", built.Error!.Code);
                continue;
            }

            var values = built.Value.Run.Arguments.Concat(built.Value.Run.Environment.Values).ToArray();
            Assert.Contains(values, v => v.Contains("40123", StringComparison.Ordinal));
            Assert.Contains(values, v => v.Contains("127.0.0.1", StringComparison.Ordinal));
        }

        // libpq still checks the certificate against the real name.
        var environment = new PostgreSqlConnector(TimeProvider.System).ToolBackup!.Build(profile, false, "/b/x", tunnel).Value.Run.Environment;
        Assert.Equal("db.example", environment["PGHOST"]);
        Assert.Equal("127.0.0.1", environment["PGHOSTADDR"]);
    }
}
