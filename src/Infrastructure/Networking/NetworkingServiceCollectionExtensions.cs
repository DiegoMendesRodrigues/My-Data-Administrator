using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Networking;

namespace MyDataAdministrator.Infrastructure.Networking;

/// <summary>Registration of the SSH tunnel adapter.</summary>
public static class NetworkingServiceCollectionExtensions
{
    /// <summary>Registers the <see cref="ITunnelFactory"/>.</summary>
    public static IServiceCollection AddMdaNetworking(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<ITunnelFactory, SshTunnelFactory>();
        return services;
    }
}
