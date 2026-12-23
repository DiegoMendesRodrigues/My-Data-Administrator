using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MySql;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>Starting a transaction on hosted MySQL and MariaDB servers, with the real driver (ADR-MDA-056).</summary>
public sealed class MySqlTransactionStartTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AServerThatTakesOneCommandAtATime_StartsTheTransactionOnTheSameConnection()
    {
        await using var server = new FakeMySqlServer { ConfusedByPipelining = true };
        await using var session = await OpenAsync(server);

        var begun = await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct);

        Assert.True(begun.IsSuccess, begun.Error?.ToString());
        Assert.Equal(1, server.Connections);
    }

    [Fact]
    public async Task AConnectionThatBreaksWhenTheTransactionStarts_IsOpenedAgain()
    {
        await using var server = new FakeMySqlServer();
        var drops = 1;
        server.DropsOn = text => text.StartsWith("start transaction", StringComparison.OrdinalIgnoreCase) && Interlocked.Decrement(ref drops) >= 0;
        await using var session = await OpenAsync(server);

        var begun = await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct);

        Assert.True(begun.IsSuccess, begun.Error?.ToString());
        Assert.Equal(2, server.Connections);
    }

    [Fact]
    public async Task AServerThatNeverStartsATransaction_SaysThatTheConnectionWasLost_NotThatTheSessionIsClosed()
    {
        await using var server = new FakeMySqlServer { DropsOn = text => text.StartsWith("start transaction", StringComparison.OrdinalIgnoreCase) };
        await using var session = await OpenAsync(server);

        var begun = await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct);

        Assert.Equal("mariadb.unreachable", begun.Error!.Code);
        Assert.True(session.IsOpen);
    }

    private static async Task<IDatabaseSession> OpenAsync(FakeMySqlServer server)
    {
        var options = new ConnectionOptions(server.Endpoint, "shop", "tester", null, false, false, TimeSpan.FromSeconds(5), new Dictionary<string, string>());
        var opened = await new MariaDbConnector(TimeProvider.System).ConnectionFactory.OpenAsync(options, Ct);
        Assert.True(opened.IsSuccess, opened.Error?.ToString());
        ((IReconnectableSession)opened.Value!).AttachReconnection((use, _) => use(options));
        return opened.Value!;
    }
}
