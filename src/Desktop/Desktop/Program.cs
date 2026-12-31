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
        // Before anything that touches the data folder: it only looks at the installed files.
        if (args.Contains(InstallationCheck.Argument))
        {
            return InstallationCheck.Run(AppContext.BaseDirectory, Console.Out);
        }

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
                PurgeInBackground(host.Services);
                _ = Task.Run(() => host.Services.GetRequiredService<IMetricsCollectionLoop>().RunAsync(collectorStop.Token));
                ApplyLanguage(host.Services);
            }

            // Only the user can give up a database whose key is gone: it is put aside, never removed.
            Action? setAside = startupError?.Code == LocalDatabaseProtection.KeyMissingCode
                ? host.Services.GetRequiredService<LocalDatabaseProtection>().SetAside
                : null;
            var exitCode = BuildAvaloniaApp(() => new App(host.Services, startupError, setAside))
                .StartWithClassicDesktopLifetime(args);

            // The window is gone: nothing that stops or disposes the services may wait for its thread.
            SynchronizationContext.SetSynchronizationContext(null);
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
        // Encryption first (ADR-MDA-053): the migrations open the database with its key.
        var protection = services.GetRequiredService<LocalDatabaseProtection>()
            .PrepareAsync(CancellationToken.None).GetAwaiter().GetResult();
        if (protection.IsFailure)
        {
            return protection.Error;
        }

        using var scope = services.CreateScope();
        var result = scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>()
            .InitializeAsync(CancellationToken.None).GetAwaiter().GetResult();
        return result.IsFailure ? result.Error : null;
    }

    /// <summary>
    /// Applies the retentions of the SQL history (ADR-MDA-006), of the audit trail (ADR-MDA-016) and of the synchronizations without
    /// delaying the window. One that fails does not stop the others.
    /// </summary>
    private static void PurgeInBackground(IServiceProvider services) =>
        _ = Task.Run(async () =>
        {
            await PurgeAsync<IQueryHistoryUseCases>(services, "SQL history", useCases => useCases.PurgeAsync(CancellationToken.None));
            await PurgeAsync<IAuditUseCases>(services, "Audit", useCases => useCases.PurgeAsync(CancellationToken.None));
            await PurgeAsync<IMigrationHistoryUseCases>(services, "Migration history", useCases => useCases.PurgeAsync(CancellationToken.None));
        });

    private static async Task PurgeAsync<TUseCases>(IServiceProvider services, string name, Func<TUseCases, Task<Result<int>>> purge)
        where TUseCases : notnull
    {
        try
        {
            using var scope = services.CreateScope();
            var purged = await purge(scope.ServiceProvider.GetRequiredService<TUseCases>());
            if (purged.IsSuccess && purged.Value > 0)
            {
                Log.Information("{Retention} retention removed {Count} entries", name, purged.Value);
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "{Retention} retention could not run", name);
        }
    }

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
