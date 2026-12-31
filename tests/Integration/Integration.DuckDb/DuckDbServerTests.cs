using DuckDB.NET.Data;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.DuckDb;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.DuckDb;

public sealed class DuckDbServerTests
{
    [Theory]
    [InlineData("SELECT * FROM t WHERE a = $a AND b = $b_2", "SELECT * FROM t WHERE a = @a AND b = @b_2")]
    [InlineData("SELECT '$a', \"$b\", $$ $c $$ -- $d\nFROM t WHERE e = $e /* $f */", "SELECT '$a', \"$b\", $$ $c $$ -- $d\nFROM t WHERE e = @e /* $f */")]
    public void Rewrite_ChangesOnlyTheParameters(string text, string expected) => Assert.Equal(expected, DuckDbServerConnection.Rewrite(text));

    [Theory]
    [InlineData("duck.example", true, SslMode.VerifyFull)]
    [InlineData("duck.example", false, SslMode.Require)]
    [InlineData("192.168.0.10", false, SslMode.Require)]
    [InlineData("localhost.example", false, SslMode.Require)]
    [InlineData("localhost", false, SslMode.Prefer)]
    [InlineData("127.0.0.1", false, SslMode.Prefer)]
    [InlineData("localhost", true, SslMode.VerifyFull)]
    public void TheConnectionString_NeverAllowsClearText_OutsideThisComputer(string host, bool requireTls, SslMode expected)
    {
        var options = new ConnectionOptions(
            host + ":5433", null, " ana ", null, false, requireTls, TimeSpan.FromSeconds(5), new Dictionary<string, string>());

        var built = new DuckDbConnectionFactory(new DuckDbProvider(), TimeProvider.System).BuildServerConnectionString(options).Value;

        Assert.Equal((host, 5433, "ana", expected), (built.Host, built.Port, built.Username, built.SslMode));
        Assert.Null(built.Password);
        Assert.False(built.IncludeErrorDetail);
    }

    // EXPORT DATABASE writes where the engine runs: this computer for a file, the server's machine for a server.
    [Fact]
    public async Task TheBackupFolder_IsOnTheServer_OnlyInServerMode()
    {
        var connector = new DuckDbConnector(TimeProvider.System);
        var descriptor = new SessionDescriptor(
            SessionId.New(), ConnectionId.New(), new ConnectorId(DuckDbConnector.Id), "duck", null, DateTimeOffset.UnixEpoch, SessionState.Open);
        await using var server = new DuckDbSession(new DuckDbServerConnection(new NpgsqlConnection()), descriptor, new DuckDbProvider(), false);
        await using var file = new DuckDbSession(new DuckDBConnection("Data Source=:memory:"), descriptor, new DuckDbProvider(), false);

        Assert.True(connector.Backup!.PathIsOnServerOf(server));
        Assert.False(connector.Backup.PathIsOnServerOf(file));
    }
}
