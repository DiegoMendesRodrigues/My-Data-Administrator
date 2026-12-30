using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>A trusted SSH server key, as listed in the preferences.</summary>
/// <param name="Host">Server.</param>
/// <param name="Port">Port.</param>
/// <param name="Label">Server and fingerprint.</param>
public sealed record TrustedHostKeyRow(string Host, int Port, string Label);

/// <summary>The trusted SSH server keys (ADR-MDA-088): removing one makes the next connection ask again.</summary>
public sealed partial class PreferencesViewModel
{
    /// <summary>Trusted keys.</summary>
    public ObservableCollection<TrustedHostKeyRow> HostKeys { get; } = [];

    /// <summary>Whether there is no trusted key.</summary>
    public bool HasNoHostKeys => HostKeys.Count == 0;

    private async Task LoadHostKeysAsync()
    {
        var loaded = await useCases.RunAsync<ISshHostKeyUseCases, Result<IReadOnlyList<SshKnownHostDto>>>(
            uc => uc.ListAsync(CancellationToken.None));
        HostKeys.Clear();
        foreach (var key in loaded.IsSuccess ? loaded.Value : [])
        {
            HostKeys.Add(new TrustedHostKeyRow(key.Host, key.Port, $"{key.Host}:{key.Port}  {key.Algorithm}  SHA256:{key.Sha256}"));
        }

        OnPropertyChanged(nameof(HasNoHostKeys));
    }

    [RelayCommand]
    private async Task RemoveHostKeyAsync(TrustedHostKeyRow row)
    {
        var removed = await useCases.RunAsync<ISshHostKeyUseCases, Result<Unit>>(
            uc => uc.RemoveAsync(row.Host, row.Port, CancellationToken.None));
        ErrorMessage = removed.IsFailure ? Messages.Translate(removed.Error.Message) : null;
        await LoadHostKeysAsync();
    }
}
