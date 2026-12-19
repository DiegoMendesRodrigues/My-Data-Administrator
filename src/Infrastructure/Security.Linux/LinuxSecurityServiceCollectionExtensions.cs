using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Infrastructure.Security.Linux;

/// <summary>Registration of the Linux secret store.</summary>
public static class LinuxSecurityServiceCollectionExtensions
{
    /// <summary>Registers <see cref="SecretServiceStore"/> as the <see cref="ISecretStore"/>.</summary>
    [SupportedOSPlatform("linux")]
    public static IServiceCollection AddMdaLinuxSecretStore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<ISecretStore, SecretServiceStore>();
    }
}
