using System.Data.Common;
using Microsoft.Data.Sqlite;
using MyDataAdministrator.Connectors.Isolation;

if (args is not ["--pipe", { Length: > 0 } pipe])
{
    return 64;
}

return await HostServer.RunAsync(pipe, id => id == "sqlite" ? TestFactory.Instance : null).ConfigureAwait(false);

/// <summary>SQLite with fault functions, so the tests can crash, hang and slow down the helper on purpose.</summary>
internal sealed class TestFactory : DbProviderFactory
{
    public static readonly TestFactory Instance = new();

    public override DbConnection CreateConnection()
    {
        var connection = new SqliteConnection();
        connection.CreateFunction("test_crash", () => { Environment.FailFast("test: simulated native crash"); return 0; });
        connection.CreateFunction("test_hang", () => { Thread.Sleep(Timeout.Infinite); return 0; });
        connection.CreateFunction("test_sleep", (long ms) => { Thread.Sleep((int)ms); return 1; });
        connection.CreateFunction("test_mute", () => { HostServer.MuteHeartbeats = true; Thread.Sleep(Timeout.Infinite); return 0; });
        connection.CreateFunction("test_env", (string name) => Environment.GetEnvironmentVariable(name));
        connection.CreateFunction("test_pid", () => Environment.ProcessId);
        return connection;
    }
}
