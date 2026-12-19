using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application;
using MyDataAdministrator.Infrastructure.Logging;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Security;
using Serilog;

namespace MyDataAdministrator.Desktop;

/// <summary>Composition root (DADS §13.3): the single host of the application.</summary>
internal static class DesktopHost
{
    /// <summary>Builds the host. Serilog must already be configured in <see cref="Log.Logger"/>.</summary>
    public static IHost Build(string[] args, AppPaths paths)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
            ApplicationName = "MyDataAdministrator",
        });

        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(Log.Logger, dispose: false);

        // Scope validation always on. Build-time validation of every registration is enabled once
        // all ports exist (connector registry, session manager, secret store and statement
        // classifier arrive in Sprint 3).
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = false,
        }));

        builder.Services.AddSingleton<ISensitiveDataRedactor, SensitiveDataRedactor>();
        builder.Services.AddMdaApplication();
        builder.Services.AddMdaPersistence(new LocalStorageOptions(paths.DatabasePath));
        builder.Services.AddMdaPresentation(new AppInfo(ProductVersion(), paths.DataDirectory));

        return builder.Build();
    }

    private static string ProductVersion()
    {
        var version = typeof(DesktopHost).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }
}
