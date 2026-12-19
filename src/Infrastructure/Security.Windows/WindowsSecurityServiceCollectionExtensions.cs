using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Infrastructure.Security.Windows;

/// <summary>Registration of the Windows secret store.</summary>
public static class WindowsSecurityServiceCollectionExtensions
{
    /// <summary>Registers <see cref="WindowsCredentialStore"/> as the <see cref="ISecretStore"/>.</summary>
    [SupportedOSPlatform("windows")]
    public static IServiceCollection AddMdaWindowsSecretStore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<ISecretStore, WindowsCredentialStore>();
    }
}
