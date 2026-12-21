using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Infrastructure.Cloud.Azure;

/// <summary>Registration of the Azure identity adapter.</summary>
public static class AzureIdentityServiceCollectionExtensions
{
    /// <summary>Registers the Microsoft Entra token provider (stateless singleton).</summary>
    public static IServiceCollection AddMdaAzureIdentity(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IAccessTokenProvider, AzureTokenProvider>();
    }
}
