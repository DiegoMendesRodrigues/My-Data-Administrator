using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>The notice of a new version (ADR-MDA-007): it says and opens the website, nothing more.</summary>
public sealed partial class UpdatesViewModel(IUseCaseRunner useCases, AppInfo app) : ViewModelBase
{
    /// <summary>The only page the notice opens.</summary>
    public static readonly Uri DownloadPage = new("https://mydataadministrator.aplicativoia.online");

    /// <summary>A check the user asked for was answered; true when there is a new version.</summary>
    public event EventHandler<bool>? Answered;

    /// <summary>What to tell in the status bar; null when there is nothing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    private string? _notice;

    /// <summary>Whether there is something to tell.</summary>
    public bool HasNotice => Notice is not null;

    /// <summary>Whether the application looks for a new version on its own.</summary>
    public async Task<bool> IsAutomaticAsync()
    {
        var enabled = await useCases.RunAsync<IUpdateCheckUseCases, Result<bool>>(uc => uc.GetEnabledAsync(CancellationToken.None));
        return enabled.IsSuccess && enabled.Value;
    }

    /// <summary>Turns the automatic check on or off.</summary>
    public Task SetAutomaticAsync(bool enabled) =>
        useCases.RunAsync<IUpdateCheckUseCases, Result<Unit>>(uc => uc.SetEnabledAsync(enabled, CancellationToken.None));

    /// <summary>At start: says something only when the check is on and there is a newer version.</summary>
    public async Task CheckAtStartAsync()
    {
        var found = await FindAsync(automatic: true);
        if (found.IsSuccess && found.Value is { } version)
        {
            Notice = Strings.Format(Strings.UpdateAvailable, version);
        }
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task CheckAsync()
    {
        var found = await FindAsync(automatic: false);
        if (found.IsFailure)
        {
            Notice = Strings.UpdateCheckFailed;
            return;
        }

        Notice = found.Value is { } version ? Strings.Format(Strings.UpdateAvailable, version) : null;
        Answered?.Invoke(this, found.Value is not null);
    }

    private Task<Result<string?>> FindAsync(bool automatic)
    {
        var current = app.Version;
        return useCases.RunAsync<IUpdateCheckUseCases, Result<string?>>(uc => uc.FindOtherAsync(current, automatic, CancellationToken.None));
    }
}
