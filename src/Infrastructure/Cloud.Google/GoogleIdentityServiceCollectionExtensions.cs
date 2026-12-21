using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Infrastructure.Cloud.Google;

/// <summary>Registration of the Google identity adapter.</summary>
public static class GoogleIdentityServiceCollectionExtensions
{
    /// <summary>Registers the Google Cloud IAM token provider (stateless singleton).</summary>
    public static IServiceCollection AddMdaGoogleIdentity(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IAccessTokenProvider, GoogleTokenProvider>();
    }
}
