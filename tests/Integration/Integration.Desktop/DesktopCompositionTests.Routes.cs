using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.IntegrationTests.Desktop;

public sealed partial class DesktopCompositionTests
{
    [Fact]
    public void EveryConnectorThatDeclaresSsh_CanSayWhereTheTunnelGoes()
    {
        var registry = _host.Services.GetRequiredService<IConnectorRegistry>();
        foreach (var descriptor in registry.GetAll().Where(d => d.Network.Modes != NetworkModes.None))
        {
            Assert.True(registry.TryGet(new ConnectorId(descriptor.Id), out var connector));
            var endpoint = descriptor.Id is "cosmosdb" or "dynamodb" ? "db.internal:8000" : "db.internal:5000";
            var profile = ConnectionProfile.Create(
                "a", new ConnectorId(descriptor.Id), EnvironmentKind.Test, AuthenticationKind.None, endpoint, "base", null, null,
                false, false, 15, DateTimeOffset.UnixEpoch).Value;

            var target = connector!.ConnectionFactory.TunnelTargetFor(ConnectionOptions.FromProfile(profile, null));

            Assert.True(target.IsSuccess, $"{descriptor.Id}: {(target.IsFailure ? target.Error.Code : null)}");
        }
    }
}
