using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Infrastructure.Cloud.Aws;

/// <summary>Registration of the AWS identity adapter.</summary>
public static class AwsIdentityServiceCollectionExtensions
{
    /// <summary>Registers the AWS IAM token provider (stateless singleton).</summary>
    public static IServiceCollection AddMdaAwsIdentity(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IAccessTokenProvider, AwsTokenProvider>();
    }
}
