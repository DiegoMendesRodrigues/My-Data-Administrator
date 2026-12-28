using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;

namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>The route of a connection and the trusted server keys in the local database (ADR-MDA-088).</summary>
public sealed class NetworkRoutePersistenceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-tests", Guid.NewGuid().ToString("N"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory))
        {
            TestFolder.Delete(_directory);
        }
    }

    private async Task<ServiceProvider> BuildAsync()
    {
        var services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton(TimeProvider.System)
            .AddMdaPersistence(new LocalStorageOptions(Path.Combine(_directory, "mda.db")))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = services.CreateAsyncScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct)).IsSuccess);
        return services;
    }

    [Fact]
    public async Task TheRouteComesBackAsSaved_AndARemovedRouteStaysRemoved()
    {
        await using var services = await BuildAsync();
        var route = NetworkRoute.Create(
            NetworkRouteKind.Ssh, "bastion", 2222, "deploy", SshAuthKind.PrivateKey, Path.Combine(_directory, "key"),
            new SecretReference("memory", Guid.NewGuid().ToString()),
            new ProxyHop(ProxyHopKind.Http, "proxy", 3128, "p", new SecretReference("memory", Guid.NewGuid().ToString()))).Value;
        var profile = ConnectionProfile.Create(
            "a", new ConnectorId("postgresql"), EnvironmentKind.Test, AuthenticationKind.None, "db", null, null, null,
            false, false, 15, DateTimeOffset.UnixEpoch, route: route).Value;
        await using (var scope = services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
            Assert.True((await repository.AddAsync(profile, Ct)).IsSuccess);
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
            var saved = (await repository.GetAsync(profile.Id, Ct)).Value;
            Assert.Equal(route, saved.Route);
            var direct = saved.Update(
                saved.Name, saved.Environment, saved.Authentication, saved.Endpoint, saved.DatabaseOrCatalog, saved.UserName,
                saved.ReadOnly, saved.RequireTls, saved.ConnectTimeoutSeconds, saved.Group, DateTimeOffset.UnixEpoch);
            Assert.True(direct.IsSuccess);
            Assert.True((await repository.UpdateAsync(saved, Ct)).IsSuccess);
        }

        await using (var scope = services.CreateAsyncScope())
        {
            Assert.Null((await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>().GetAsync(profile.Id, Ct)).Value.Route);
        }
    }

    [Fact]
    public async Task ATrustedKeyIsNeverReplaced_OnlyRemoved()
    {
        await using var services = await BuildAsync();
        await using var scope = services.CreateAsyncScope();
        var hosts = scope.ServiceProvider.GetRequiredService<ISshKnownHostRepository>();
        var key = new SshKnownHost("bastion", 22, "ssh-ed25519", "first", DateTimeOffset.UnixEpoch);
        Assert.True((await hosts.AddAsync(key, Ct)).IsSuccess);

        await hosts.AddAsync(key with { Sha256 = "second" }, Ct);

        Assert.Equal("first", (await hosts.GetAsync("bastion", 22, Ct)).Value!.Sha256);
        Assert.Null((await hosts.GetAsync("bastion", 2222, Ct)).Value);
        Assert.True((await hosts.RemoveAsync("bastion", 22, Ct)).IsSuccess);
        Assert.Empty((await hosts.ListAsync(Ct)).Value);
    }
}
