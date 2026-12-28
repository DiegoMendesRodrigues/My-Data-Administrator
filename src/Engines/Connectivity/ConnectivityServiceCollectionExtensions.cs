using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.Application.Abstractions.Sessions;

namespace MyDataAdministrator.Engines.Connectivity;

/// <summary>Registration of the connectivity engine.</summary>
public static class ConnectivityServiceCollectionExtensions
{
    /// <summary>
    /// Registers the <see cref="ConnectorRegistry"/> over every registered
    /// <see cref="IDatabaseConnector"/> and the singleton session manager.
    /// </summary>
    public static IServiceCollection AddMdaConnectivity(this IServiceCollection services, ConnectivityOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(options ?? new ConnectivityOptions());
        services.AddSingleton<IConnectorRegistry, ConnectorRegistry>();
        services.AddSingleton<ICredentialSource, CredentialSource>();
        services.AddSingleton<IConnectionTransport, TunnelManager>();
        services.AddSingleton<SessionManager>();
        services.AddSingleton<ISessionManager>(sp => sp.GetRequiredService<SessionManager>());
        return services;
    }
}
