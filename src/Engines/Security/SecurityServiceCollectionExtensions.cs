using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.Security;

namespace MyDataAdministrator.Engines.Security;

/// <summary>Registers the Security Engine.</summary>
public static class SecurityServiceCollectionExtensions
{
    /// <summary>Registers the risk policy and the confirmation tokens.</summary>
    public static IServiceCollection AddMdaSecurity(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IRiskEvaluator, RiskEvaluator>();
        services.TryAddSingleton<IConfirmationTokens, ConfirmationTokens>();
        return services;
    }
}
