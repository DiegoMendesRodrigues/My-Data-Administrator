using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Connections;
using static MyDataAdministrator.UI.Tests.ShellAndPagesTests;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The SSH/Proxy tab of the connection form (ADR-MDA-088).</summary>
public sealed class ConnectionRouteViewModelTests
{
    private static readonly NetworkRouteDto Route = new(
        "Ssh", "bastion", 2222, "deploy", "Password", null, new ProxyHopDto("Http", "proxy", 3128, "p"));

    [Fact]
    public async Task Edit_LoadsTheRoute_AndSavingKeepsItAndItsPasswords()
    {
        var profile = new ConnectionProfileDto(Guid.NewGuid(), "a", "pg", "Test", "UsernamePassword", "db:5432", "sales", "ana", false, false, 20, true, null, Route: Route);
        var backend = new FakeBackend
        {
            Connections = [profile],
            Connectors = [new ConnectorDto("pg", "PostgreSQL", "Relational", ["UsernamePassword"]) { Network = NetworkModes.SshForward }],
        };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);
        await connections.Connections[0].EditCommand.ExecuteAsync(null);
        var editor = connections.Editor!;

        Assert.True(editor.ShowRoute);
        Assert.Equal(("Ssh", "bastion", "2222", "deploy", "Http", "proxy"),
            (editor.SelectedRouteKind!.Value, editor.RouteHost, editor.RoutePort, editor.RouteUser, editor.SelectedProxyKind!.Value, editor.ProxyHost));
        Assert.True(editor.ShowHttpProxyWarning);

        await editor.SaveCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.Updated);
        Assert.Equal((Route, SecretUpdate.Keep, SecretUpdate.Keep), (request.Route, request.RouteSecret, request.ProxySecret));
    }

    [Fact]
    public async Task Edit_ChoosingADirectConnection_RemovesTheRouteAndItsPasswords()
    {
        var profile = new ConnectionProfileDto(Guid.NewGuid(), "a", "pg", "Test", "UsernamePassword", "db:5432", "sales", "ana", false, false, 20, true, null, Route: Route);
        var backend = new FakeBackend
        {
            Connections = [profile],
            Connectors = [new ConnectorDto("pg", "PostgreSQL", "Relational", ["UsernamePassword"]) { Network = NetworkModes.SshForward }],
        };
        var connections = Build(backend).Connections;
        await connections.RefreshCommand.ExecuteAsync(null);
        await connections.Connections[0].EditCommand.ExecuteAsync(null);
        var editor = connections.Editor!;

        editor.SelectedRouteKind = editor.RouteKinds[0];
        await editor.SaveCommand.ExecuteAsync(null);

        var request = Assert.Single(backend.Updated);
        Assert.Equal((null, SecretUpdate.Clear, SecretUpdate.Clear), (request.Route, request.RouteSecret, request.ProxySecret));
    }
}
