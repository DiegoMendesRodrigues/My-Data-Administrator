using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>The SSL tab of the connection form (ADR-MDA-063).</summary>
public sealed partial class ConnectionEditorViewModel
{
    private TlsSupport? Tls => _connectors.FirstOrDefault(c => c.Id == SelectedConnector?.Value)?.Tls;

    /// <summary>Whether the connector has SSL settings; then the SSL mode takes the place of "Require TLS".</summary>
    public bool ShowSsl => Tls is not null;

    /// <summary>Whether "Require TLS" is offered: only for connectors without an SSL tab.</summary>
    public bool ShowRequireTls => !ShowSsl;

    /// <summary>Whether a client certificate can be sent.</summary>
    public bool ShowClientCertificate => Tls?.ClientCertificate == true;

    /// <summary>SSL modes of the connector; the first keeps its default.</summary>
    public ObservableCollection<ChoiceItem> SslModes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSslWarning))]
    private ChoiceItem? _selectedSslMode;

    [ObservableProperty]
    private string _sslCa = string.Empty;

    [ObservableProperty]
    private string _sslCertificate = string.Empty;

    [ObservableProperty]
    private string _sslKey = string.Empty;

    /// <summary>
    /// Whether the mode does not validate the server, which the user is told (EFT, TLS). The default of every connector of this tab
    /// is one of them.
    /// </summary>
    public bool ShowSslWarning => ShowSsl && !SavedRequireTls;

    /// <summary>Label of the CA field.</summary>
    public string SslCaText => Tls?.CaPinsServer == true ? Strings.SslServerCertificate : Strings.SslCa;

    private bool SavedRequireTls => ShowSsl ? SelectedSslMode?.Value is { Length: > 0 } mode && TlsModes.Validates(mode) : RequireTls;

    private void ResetTls()
    {
        SslModes.Clear();
        SslModes.Add(new ChoiceItem(string.Empty, Strings.SslModeDefault));
        foreach (var mode in Tls?.Modes ?? [])
        {
            SslModes.Add(new ChoiceItem(mode, mode));
        }

        SelectedSslMode = SslModes[0];
        SslCa = SslCertificate = SslKey = string.Empty;
        OnPropertyChanged(nameof(ShowSsl));
        OnPropertyChanged(nameof(ShowSslWarning));
        OnPropertyChanged(nameof(ShowRequireTls));
        OnPropertyChanged(nameof(ShowClientCertificate));
        OnPropertyChanged(nameof(SslCaText));
    }

    private void LoadTls(ConnectionProfileDto profile)
    {
        string? Option(string key) => profile.ProviderOptions?.FirstOrDefault(o => string.Equals(o.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

        // A profile saved with "Require TLS" and no mode is verify-full.
        var mode = Option(TlsOptionKeys.Mode) ?? (profile.RequireTls ? TlsModes.VerifyFull : string.Empty);
        SelectedSslMode = SslModes.FirstOrDefault(m => m.Value == mode) ?? SslModes.FirstOrDefault();
        SslCa = Option(TlsOptionKeys.Ca) ?? string.Empty;
        SslCertificate = Option(TlsOptionKeys.Certificate) ?? string.Empty;
        SslKey = Option(TlsOptionKeys.Key) ?? string.Empty;
    }

    private void AddTlsOptions(Dictionary<string, string> options)
    {
        if (!ShowSsl)
        {
            return;
        }

        foreach (var (key, value) in new[]
        {
            (TlsOptionKeys.Mode, SelectedSslMode?.Value), (TlsOptionKeys.Ca, SslCa),
            (TlsOptionKeys.Certificate, ShowClientCertificate ? SslCertificate : null), (TlsOptionKeys.Key, ShowClientCertificate ? SslKey : null),
        })
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                options[key] = value.Trim();
            }
        }
    }

    [RelayCommand]
    private async Task BrowseCertificateAsync(string field)
    {
        if (await _files.PickCertificateFileAsync() is not { } path)
        {
            return;
        }

        switch (field)
        {
            case "ca":
                SslCa = path;
                break;
            case "cert":
                SslCertificate = path;
                break;
            default:
                SslKey = path;
                break;
        }
    }
}
