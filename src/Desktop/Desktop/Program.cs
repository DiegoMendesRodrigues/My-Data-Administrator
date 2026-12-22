using System.Globalization;
using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Appearance;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Logging;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.Resources;
using Serilog;

namespace MyDataAdministrator.Desktop;

/// <summary>Entry point: logging, host, local database, then the Avalonia lifetime.</summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Before the log: a change of data folder is applied first, and nothing is created when the chosen folder is gone.
        AppPaths paths;
        try
        {
            if (PrepareDataFolder(out paths) is { } problem)
            {
                return ShowLocationProblem(args, problem);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException
            or Microsoft.Data.Sqlite.SqliteException)
        {
            return ShowLocationProblem(args, Strings.Format(Strings.StartupCopyFailed, ex.Message));
        }

        paths.EnsureDataDirectory();
        Log.Logger = new LoggerConfiguration()
            .Configure(paths.LogDirectory, new SensitiveDataRedactor())
            .CreateLogger();
        RegisterUnhandledExceptionLogging();

        try
        {
            Log.Information("My Data Administrator starting");
            using var collectorStop = new CancellationTokenSource();
            using var host = DesktopHost.Build(args, paths);
            host.Start();

            var startupError = InitializeLocalDatabase(host.Services);
            if (startupError is null)
            {
                PurgeQueryHistoryInBackground(host.Services);
                PurgeAuditInBackground(host.Services);
                PurgeMigrationHistoryInBackground(host.Services);
                _ = Task.Run(() => host.Services.GetRequiredService<IMetricsCollectionLoop>().RunAsync(collectorStop.Token));
                _ = Task.Run(() => host.Services.GetRequiredService<IScheduleLoop>().RunAsync(collectorStop.Token));
                ApplyLanguage(host.Services);
            }

            var exitCode = BuildAvaloniaApp(() => new App(host.Services, startupError))
                .StartWithClassicDesktopLifetime(args);

            collectorStop.Cancel();
            host.StopAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            Log.Information("My Data Administrator stopped with code {ExitCode}", exitCode);
            return startupError is null ? exitCode : 1;
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "My Data Administrator terminated unexpectedly");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    // Returns the message to show when the chosen folder cannot be used.
    private static string? PrepareDataFolder(out AppPaths paths)
    {
        if (!AppPaths.IsOverridden && DataLocation.Read(AppPaths.DefaultDirectory()) is { } pointer)
        {
            if (!Directory.Exists(pointer.Path))
            {
                paths = new AppPaths(pointer.Path);
                return Strings.Format(Strings.StartupFolderMissing, pointer.Path);
            }

            DataLocation.CopyPending(AppPaths.DefaultDirectory());
        }

        paths = AppPaths.Resolve();
        return null;
    }

    private static int ShowLocationProblem(string[] args, string message)
    {
        BuildAvaloniaApp(() => new App(new StartupErrorWindow(
                message, Strings.StartupUseDefaultFolder, () => DataLocation.Reset(AppPaths.DefaultDirectory()))))
            .StartWithClassicDesktopLifetime(args);
        return 1;
    }

    /// <summary>The language chosen in the preferences; "system" keeps the one of the operating system.</summary>
    private static void ApplyLanguage(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<IAppearanceUseCases>()
            .GetAsync(CancellationToken.None).GetAwaiter().GetResult();
        if (settings.IsSuccess && settings.Value.Language != AppearanceSettingsDto.LanguageSystem)
        {
            var culture = CultureInfo.GetCultureInfo(settings.Value.Language);
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.CurrentUICulture = culture;
            Strings.Culture = culture;
        }
    }

    /// <summary>Used by the Avalonia designer.</summary>
    public static AppBuilder BuildAvaloniaApp() => BuildAvaloniaApp(() => new App());

    private static AppBuilder BuildAvaloniaApp(Func<App> factory) =>
        AppBuilder.Configure(factory)
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static Error? InitializeLocalDatabase(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var result = scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>()
            .InitializeAsync(CancellationToken.None).GetAwaiter().GetResult();
        return result.IsFailure ? result.Error : null;
    }

    /// <summary>Applies the SQL history retention (ADR-MDA-006) without delaying the window.</summary>
    private static void PurgeQueryHistoryInBackground(IServiceProvider services) =>
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = services.CreateScope();
                var purged = await scope.ServiceProvider.GetRequiredService<IQueryHistoryUseCases>()
                    .PurgeAsync(CancellationToken.None);
                if (purged.IsSuccess && purged.Value > 0)
                {
                    Log.Information("SQL history retention removed {Count} entries", purged.Value);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "SQL history retention could not run");
            }
        });

    /// <summary>Applies the audit trail retention (ADR-MDA-016) without delaying the window.</summary>
    private static void PurgeAuditInBackground(IServiceProvider services) =>
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = services.CreateScope();
                var purged = await scope.ServiceProvider.GetRequiredService<IAuditUseCases>()
                    .PurgeAsync(CancellationToken.None);
                if (purged.IsSuccess && purged.Value > 0)
                {
                    Log.Information("Audit retention removed {Count} events", purged.Value);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Audit retention could not run");
            }
        });

    private static void PurgeMigrationHistoryInBackground(IServiceProvider services) =>
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = services.CreateScope();
                var purged = await scope.ServiceProvider.GetRequiredService<IMigrationHistoryUseCases>()
                    .PurgeAsync(CancellationToken.None);
                if (purged.IsSuccess && purged.Value > 0)
                {
                    Log.Information("Migration history retention removed {Count} runs", purged.Value);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Migration history retention could not run");
            }
        });

    private static void RegisterUnhandledExceptionLogging()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Fatal(e.ExceptionObject as Exception, "Unhandled exception");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };
    }
}
