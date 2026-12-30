using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>The SSH/Proxy tab of the connection form (ADR-MDA-088).</summary>
public sealed partial class ConnectionEditorViewModel
{
    private const int DefaultSshPort = 22;
    private const int DefaultSocksPort = 1080;

    private SshHostKeyDto? _pendingKey;

    private NetworkModes Network => _connectors.FirstOrDefault(c => c.Id == SelectedConnector?.Value)?.Network ?? NetworkModes.None;

    /// <summary>Whether the connector can use a tunnel or a proxy.</summary>
    public bool ShowRoute => Network != NetworkModes.None;

    /// <summary>Ways to connect.</summary>
    public ObservableCollection<ChoiceItem> RouteKinds { get; } = [];

    /// <summary>Ways the SSH server authenticates.</summary>
    public IReadOnlyList<ChoiceItem> SshAuthKinds { get; } =
    [
        new(nameof(SshAuthKind.Password), Strings.RouteAuthPassword),
        new(nameof(SshAuthKind.PrivateKey), Strings.RouteAuthKey),
    ];

    /// <summary>Proxies in front of the SSH server.</summary>
    public IReadOnlyList<ChoiceItem> ProxyKinds { get; } =
    [
        new(string.Empty, Strings.RouteNoProxy),
        new(nameof(ProxyHopKind.Socks5), "SOCKS5"),
        new(nameof(ProxyHopKind.Socks4), "SOCKS4"),
        new(nameof(ProxyHopKind.Http), "HTTP"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRoute), nameof(IsSsh), nameof(IsSocks), nameof(RouteHostText), nameof(RoutePortHint), nameof(ShowPrivateKey), nameof(RouteSecretText), nameof(ShowProxy), nameof(ShowHttpProxyWarning))]
    private ChoiceItem? _selectedRouteKind;

    [ObservableProperty]
    private string _routeHost = string.Empty;

    [ObservableProperty]
    private string _routePort = string.Empty;

    [ObservableProperty]
    private string _routeUser = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPrivateKey), nameof(RouteSecretText))]
    private ChoiceItem? _selectedSshAuth;

    [ObservableProperty]
    private string _routeKeyPath = string.Empty;

    [ObservableProperty]
    private string _routeSecret = string.Empty;

    [ObservableProperty]
    private bool _clearRouteSecret;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowProxy), nameof(ShowHttpProxyWarning))]
    private ChoiceItem? _selectedProxyKind;

    [ObservableProperty]
    private string _proxyHost = string.Empty;

    [ObservableProperty]
    private string _proxyPort = string.Empty;

    [ObservableProperty]
    private string _proxyUser = string.Empty;

    [ObservableProperty]
    private string _proxySecret = string.Empty;

    [ObservableProperty]
    private bool _clearProxySecret;

    /// <summary>What the user is asked to confirm about the key of the SSH server; empty when nothing is pending.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingHostKey))]
    private IReadOnlyList<string> _hostKeyLines = [];

    /// <summary>Whether a server key waits for confirmation.</summary>
    public bool HasPendingHostKey => HostKeyLines.Count > 0;

    /// <summary>Whether a tunnel or proxy is chosen.</summary>
    public bool HasRoute => SelectedRouteKind is { Value.Length: > 0 };

    /// <summary>Whether the SSH tunnel is chosen.</summary>
    public bool IsSsh => SelectedRouteKind?.Value == nameof(NetworkRouteKind.Ssh);

    /// <summary>Whether the SOCKS5 proxy is chosen.</summary>
    public bool IsSocks => SelectedRouteKind?.Value == nameof(NetworkRouteKind.Socks5);

    /// <summary>Label of the server of the route.</summary>
    public string RouteHostText => IsSocks ? Strings.RouteProxyHost : Strings.RouteSshHost;

    /// <summary>Default port of the route.</summary>
    public string RoutePortHint => Strings.Format(Strings.EditorPortDefault, IsSocks ? DefaultSocksPort : DefaultSshPort);

    /// <summary>Whether a private key file is asked.</summary>
    public bool ShowPrivateKey => IsSsh && SelectedSshAuth?.Value == nameof(SshAuthKind.PrivateKey);

    /// <summary>Label of the password or passphrase.</summary>
    public string RouteSecretText => ShowPrivateKey ? Strings.RoutePassphrase : Strings.RoutePassword;

    /// <summary>Whether the proxy fields are asked.</summary>
    public bool ShowProxy => IsSsh && SelectedProxyKind is { Value.Length: > 0 };

    /// <summary>Whether the proxy receives its password in clear.</summary>
    public bool ShowHttpProxyWarning => ShowProxy && SelectedProxyKind?.Value == nameof(ProxyHopKind.Http);

    /// <summary>Whether the edited connection has a route, whose stored passwords a blank field keeps.</summary>
    public bool HasStoredRoute => _existing?.Route is not null;

    private void ResetRoute()
    {
        var chosen = SelectedRouteKind?.Value;
        RouteKinds.Clear();
        RouteKinds.Add(new ChoiceItem(string.Empty, Strings.RouteDirect));
        if (Network != NetworkModes.None)
        {
            RouteKinds.Add(new ChoiceItem(nameof(NetworkRouteKind.Ssh), Strings.RouteSsh));
        }

        if (Network.HasFlag(NetworkModes.Socks5))
        {
            RouteKinds.Add(new ChoiceItem(nameof(NetworkRouteKind.Socks5), Strings.RouteSocks));
        }

        SelectedRouteKind = RouteKinds.FirstOrDefault(k => k.Value == chosen) ?? RouteKinds[0];
        SelectedSshAuth ??= SshAuthKinds[0];
        SelectedProxyKind ??= ProxyKinds[0];
        OnPropertyChanged(nameof(ShowRoute));
    }

    private void LoadRoute(ConnectionProfileDto profile)
    {
        if (profile.Route is not { } route)
        {
            return;
        }

        SelectedRouteKind = RouteKinds.FirstOrDefault(k => k.Value == route.Kind) ?? SelectedRouteKind;
        RouteHost = route.Host;
        RoutePort = route.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        RouteUser = route.UserName ?? string.Empty;
        SelectedSshAuth = SshAuthKinds.FirstOrDefault(k => k.Value == route.SshAuth) ?? SshAuthKinds[0];
        RouteKeyPath = route.PrivateKeyPath ?? string.Empty;
        if (route.Proxy is { } proxy)
        {
            SelectedProxyKind = ProxyKinds.FirstOrDefault(k => k.Value == proxy.Kind) ?? ProxyKinds[0];
            ProxyHost = proxy.Host;
            ProxyPort = proxy.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            ProxyUser = proxy.UserName ?? string.Empty;
        }
    }

    private string? ValidateRoute()
    {
        if (!HasRoute)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(RouteHost) || (ShowProxy && string.IsNullOrWhiteSpace(ProxyHost)))
        {
            return Strings.RouteHostRequired;
        }

        return TryPort(RoutePort, IsSocks ? DefaultSocksPort : DefaultSshPort, out _) && (!ShowProxy || TryPort(ProxyPort, DefaultSocksPort, out _))
            ? null
            : Strings.RoutePortInvalid;
    }

    private static bool TryPort(string text, int fallback, out int port)
    {
        port = fallback;
        return text.Trim().Length == 0 || (int.TryParse(text.Trim(), out port) && port is >= 1 and <= 65535);
    }

    private NetworkRouteDto? ComposeRoute()
    {
        if (!HasRoute || !TryPort(RoutePort, IsSocks ? DefaultSocksPort : DefaultSshPort, out var port))
        {
            return null;
        }

        ProxyHopDto? proxy = null;
        if (ShowProxy && TryPort(ProxyPort, DefaultSocksPort, out var proxyPort))
        {
            proxy = new ProxyHopDto(SelectedProxyKind!.Value, ProxyHost.Trim(), proxyPort, NullIfBlank(ProxyUser));
        }

        return new NetworkRouteDto(
            SelectedRouteKind!.Value, RouteHost.Trim(), port, NullIfBlank(RouteUser),
            IsSsh ? SelectedSshAuth?.Value ?? nameof(SshAuthKind.Password) : nameof(SshAuthKind.Password),
            ShowPrivateKey ? NullIfBlank(RouteKeyPath) : null, proxy);
    }

    private string? TypedRouteSecret => HasRoute && RouteSecret.Length > 0 ? RouteSecret : null;

    private string? TypedProxySecret => ShowProxy && ProxySecret.Length > 0 ? ProxySecret : null;

    private SecretUpdate RouteSecretChange => !HasRoute ? SecretUpdate.Clear
        : RouteSecret.Length > 0 ? SecretUpdate.Replace
        : ClearRouteSecret ? SecretUpdate.Clear : SecretUpdate.Keep;

    private SecretUpdate ProxySecretChange => !ShowProxy ? SecretUpdate.Clear
        : ProxySecret.Length > 0 ? SecretUpdate.Replace
        : ClearProxySecret ? SecretUpdate.Clear : SecretUpdate.Keep;

    /// <summary>
    /// Before a test through SSH: whether the server key is the trusted one. A new key is shown for confirmation and a changed
    /// one stops here.
    /// </summary>
    private async Task<bool> CheckHostKeyAsync()
    {
        HostKeyLines = [];
        _pendingKey = null;
        if (!IsSsh || ComposeRoute() is not { } route)
        {
            return true;
        }

        var password = TypedProxySecret;
        var existing = _existing?.Id;
        var probe = await _useCases.RunAsync<ISshHostKeyUseCases, Result<SshHostKeyDto>>(
            uc => uc.ProbeAsync(route, password, existing, CancellationToken.None));
        if (probe.IsFailure)
        {
            TestFailed = true;
            TestResult = Services.ErrorTexts.Describe(probe.Error.Code, probe.Error.Message);
            return false;
        }

        var key = probe.Value;
        if (key.Status == SshHostKeyStatus.Known)
        {
            return true;
        }

        if (key.Status == SshHostKeyStatus.Changed)
        {
            TestFailed = true;
            TestResult = Strings.Format(Strings.HostKeyChanged, key.Host, key.Port);
            return false;
        }

        _pendingKey = key;
        TestResult = null;
        HostKeyLines =
        [
            Strings.Format(Strings.HostKeyQuestion, key.Host, key.Port),
            Strings.Format(Strings.HostKeyFingerprint, key.Algorithm, key.Sha256),
            Strings.HostKeyCheck,
        ];
        return false;
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task TrustHostKeyAsync()
    {
        if (_pendingKey is not { } key)
        {
            return;
        }

        DismissHostKey();
        var trusted = await _useCases.RunAsync<ISshHostKeyUseCases, Result<Unit>>(uc => uc.TrustAsync(key, CancellationToken.None));
        if (trusted.IsFailure)
        {
            TestFailed = true;
            TestResult = Messages.Translate(trusted.Error.Message);
            return;
        }

        await TestAsync();
    }

    [RelayCommand]
    private void DismissHostKey()
    {
        HostKeyLines = [];
        _pendingKey = null;
    }

    [RelayCommand]
    private async Task BrowseKeyAsync()
    {
        if (await _files.PickCertificateFileAsync() is { } path)
        {
            RouteKeyPath = path;
        }
    }
}
