using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MySqlConnector;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>
/// The SSH tunnel (ADR-MDA-088) against a disposable OpenSSH server. The database names <c>db-postgres</c> and
/// <c>db-mysql</c> only resolve on that server, so a connection that works went through the tunnel. Only the CI job with
/// containers runs it: <c>MDA_TEST_SSH</c> is <c>host:port;user;password</c>.
/// </summary>
public sealed partial class DesktopCompositionTests
{
    private sealed record SshServerSettings(string Host, int Port, string User, string Password, string Fingerprint);

    private static string RequireVariable(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            Assert.Skip($"{name} is not set: no SSH server for the tunnel tests.");
        }

        return value!;
    }

    private static SshServerSettings RequireSsh()
    {
        var parts = RequireVariable("MDA_TEST_SSH").Split(';');
        var address = parts[0].Split(':');
        return new SshServerSettings(
            address[0], int.Parse(address[1], CultureInfo.InvariantCulture), parts[1], parts[2], RequireVariable("MDA_TEST_SSH_FINGERPRINT"));
    }

    private static CreateConnectionRequest Tunnelled(
        SshServerSettings ssh, string connector, string endpoint, string? database, string user, string password, string? keyPath, string sshSecret) =>
        new(
            "tunnel-" + Guid.NewGuid().ToString("N")[..8], connector, "Local", "UsernamePassword", endpoint, database, user, password, false, false, 30,
            Route: new NetworkRouteDto(
                "Ssh", ssh.Host, ssh.Port, ssh.User, keyPath is null ? "Password" : "PrivateKey", keyPath, null),
            RouteSecretValue: sshSecret);

    private async Task<Guid> CreateTunnelledAsync(CreateConnectionRequest request)
    {
        var created = await RunAsync<ICreateConnectionUseCase, Result<ConnectionProfileDto>>(u => u.ExecuteAsync(request, Ct));
        Assert.True(created.IsSuccess, created.Error?.Message);
        return created.Value.Id;
    }

    private async Task<ConnectionTestDto> TestTunnelledAsync(Guid connectionId) =>
        (await RunAsync<ITestConnectionUseCase, Result<ConnectionTestDto>>(u => u.ExecuteAsync(connectionId, Ct))).Value;

    private async Task<SshHostKeyDto> ProbeAsync(SshServerSettings ssh)
    {
        var route = new NetworkRouteDto("Ssh", ssh.Host, ssh.Port, ssh.User, "Password", null, null);
        var probed = await RunAsync<ISshHostKeyUseCases, Result<SshHostKeyDto>>(u => u.ProbeAsync(route, null, null, Ct));
        Assert.True(probed.IsSuccess, probed.Error?.Message);
        return probed.Value;
    }

    private async Task TrustServerAsync(SshServerSettings ssh)
    {
        var key = await ProbeAsync(ssh);
        Assert.Equal(ssh.Fingerprint, key.Sha256);
        Assert.True((await RunAsync<ISshHostKeyUseCases, Result<Unit>>(u => u.TrustAsync(key, Ct))).IsSuccess);
    }

    private async Task<Guid> OpenTunnelledAsync(Guid connectionId)
    {
        var opened = await RunAsync<IOpenSessionUseCase, Result<SessionDescriptor>>(u => u.ExecuteAsync(connectionId, Ct));
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        return opened.Value.SessionId.Value;
    }

    private Task<Result<QueryExecutionSummaryDto>> QueryAsync(Guid sessionId, string sql) =>
        RunAsync<IExecuteQueryUseCase, Result<QueryExecutionSummaryDto>>(u => u.ExecuteAsync(
            new QueryExecutionRequest(sessionId, sql, QueryExecutionMode.Script, 30, new Dictionary<string, object?>()), null, Ct));

    private static (string User, string Password) PostgresAccount()
    {
        var admin = new NpgsqlConnectionStringBuilder(RequireVariable("MDA_TEST_POSTGRES"));
        return (admin.Username!, admin.Password!);
    }

    [Fact]
    public async Task SshTunnel_AsksToTrustTheKeyThenConnectsWithPassword()
    {
        var ssh = RequireSsh();
        var (user, password) = PostgresAccount();
        await UseMemorySecretsAsync();
        var id = await CreateTunnelledAsync(Tunnelled(ssh, "postgresql", "db-postgres:5432", "postgres", user, password, null, ssh.Password));

        var unknown = await TestTunnelledAsync(id);
        Assert.False(unknown.Succeeded);
        Assert.Equal("ssh.host_key_unknown", unknown.ErrorCode);

        await TrustServerAsync(ssh);
        var tested = await TestTunnelledAsync(id);
        Assert.True(tested.Succeeded, tested.ErrorMessage);

        var session = await OpenTunnelledAsync(id);
        var query = await QueryAsync(session, "SELECT current_database()");
        Assert.Equal("postgres", query.Value.ResultPages.Single().Rows.Single()[0]);
        Assert.True((await RunAsync<ICloseSessionUseCase, Result<Unit>>(u => u.ExecuteAsync(session, Ct))).IsSuccess);
    }

    [Fact]
    public async Task SshTunnel_AuthenticatesWithAPrivateKeyAndPassphrase()
    {
        var ssh = RequireSsh();
        var keyPath = RequireVariable("MDA_TEST_SSH_KEY");
        var passphrase = RequireVariable("MDA_TEST_SSH_PASSPHRASE");
        var admin = new MySqlConnectionStringBuilder(RequireVariable("MDA_TEST_MYSQL"));
        await UseMemorySecretsAsync();
        await TrustServerAsync(ssh);

        var wrong = await CreateTunnelledAsync(
            Tunnelled(ssh, "mysql", "db-mysql:3306", "mysql", admin.UserID, admin.Password, keyPath, passphrase + "x"));
        Assert.Equal("ssh.key_passphrase_invalid", (await TestTunnelledAsync(wrong)).ErrorCode);

        var id = await CreateTunnelledAsync(
            Tunnelled(ssh, "mysql", "db-mysql:3306", "mysql", admin.UserID, admin.Password, keyPath, passphrase));
        var tested = await TestTunnelledAsync(id);
        Assert.True(tested.Succeeded, tested.ErrorMessage);
    }

    [Fact]
    public async Task SshTunnel_RefusesAChangedServerKey()
    {
        var ssh = RequireSsh();
        var (user, password) = PostgresAccount();
        await UseMemorySecretsAsync();
        var key = await ProbeAsync(ssh);
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var known = scope.ServiceProvider.GetRequiredService<ISshKnownHostRepository>();
            Assert.True((await known.AddAsync(new SshKnownHost(key.Host, key.Port, key.Algorithm, "another-key", DateTimeOffset.UtcNow), Ct)).IsSuccess);
        }

        var id = await CreateTunnelledAsync(Tunnelled(ssh, "postgresql", "db-postgres:5432", "postgres", user, password, null, ssh.Password));

        Assert.Equal("ssh.host_key_changed", (await TestTunnelledAsync(id)).ErrorCode);
        Assert.Equal(SshHostKeyStatus.Changed, (await ProbeAsync(ssh)).Status);
        var trusted = await RunAsync<ISshHostKeyUseCases, Result<Unit>>(u => u.TrustAsync(key with { Status = SshHostKeyStatus.Changed }, Ct));
        Assert.True(trusted.IsFailure);
    }

    // Ends every SSH connection of the test user, as a restart of the SSH server would.
    private static async Task DropTunnelsAsync(string container)
    {
        var start = new ProcessStartInfo("docker");
        foreach (var argument in new[] { "exec", container, "sh", "-c", "pkill -f '^sshd[-a-z]*: mda' || true" })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        await process.WaitForExitAsync(Ct);
        Assert.Equal(0, process.ExitCode);
        await Task.Delay(TimeSpan.FromSeconds(2), Ct);
    }

    [Fact]
    public async Task SshTunnel_ReconnectsAfterADrop_AndSaysWhenATransactionWasLost()
    {
        var ssh = RequireSsh();
        var container = RequireVariable("MDA_TEST_SSH_CONTAINER");
        var (user, password) = PostgresAccount();
        await UseMemorySecretsAsync();
        await TrustServerAsync(ssh);
        var id = await CreateTunnelledAsync(Tunnelled(ssh, "postgresql", "db-postgres:5432", "postgres", user, password, null, ssh.Password));
        var session = await OpenTunnelledAsync(id);
        Assert.True((await QueryAsync(session, "SELECT 1")).Value.Succeeded);

        await DropTunnelsAsync(container);

        // The command that finds the connection broken fails and is never repeated; a following one reconnects.
        Result<QueryExecutionSummaryDto> after = await QueryAsync(session, "SELECT 1");
        for (var attempt = 0; attempt < 5 && !(after.IsSuccess && after.Value.Succeeded); attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), Ct);
            after = await QueryAsync(session, "SELECT 1");
        }

        Assert.True(after.IsSuccess && after.Value.Succeeded, after.IsFailure ? after.Error.Code : after.Value.ErrorCode);

        Assert.True((await RunAsync<ISessionTransactionUseCases, Result<SessionTransactionDto>>(
            u => Task.FromResult(u.SetManual(session, true, null)))).IsSuccess);
        Assert.True((await QueryAsync(session, "CREATE TEMPORARY TABLE mda_tunnel (id int)")).Value.Succeeded);

        await DropTunnelsAsync(container);

        var lost = await QueryAsync(session, "INSERT INTO mda_tunnel VALUES (1)");
        var code = lost.IsFailure ? lost.Error.Code : lost.Value.ErrorCode;
        Assert.EndsWith(".connection_lost_in_transaction", code, StringComparison.Ordinal);
    }
}
