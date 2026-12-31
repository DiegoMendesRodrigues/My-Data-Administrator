using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;

namespace MyDataAdministrator.Desktop;

/// <summary>Avalonia application. Receives the host's services from <see cref="Program"/>.</summary>
public sealed partial class App : Avalonia.Application
{
    private readonly IServiceProvider? _services;
    private readonly Error? _startupError;
    private readonly Action? _setAside;
    private readonly StartupErrorWindow? _locationProblem;

    /// <summary>Designer-only constructor.</summary>
    public App()
    {
    }

    /// <summary>Creates the application with the composed services and the startup outcome.</summary>
    internal App(IServiceProvider services, Error? startupError, Action? setAside = null)
    {
        _setAside = setAside;
        _services = services;
        _startupError = startupError;
    }

    /// <summary>Creates the application that only reports that the data folder cannot be used.</summary>
    internal App(StartupErrorWindow locationProblem) => _locationProblem = locationProblem;

    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && _services is not null)
        {
            desktop.MainWindow = _startupError is null
                ? new MainWindow { DataContext = _services.GetRequiredService<ShellViewModel>() }
                : ErrorWindow(_startupError);
        }

        else if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime problem && _locationProblem is not null)
        {
            problem.MainWindow = _locationProblem;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private StartupErrorWindow ErrorWindow(Error error) => _setAside is null
        ? new StartupErrorWindow(Messages.Translate(error.Message))
        : new StartupErrorWindow(Messages.Translate(error.Message), Strings.StartupNewDatabase, _setAside);
}
