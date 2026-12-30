using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>
/// Form of a new or existing connection (RF-MDA-001). The password goes straight to the OS secret
/// store; when editing, a blank password keeps the stored one.
/// </summary>
public sealed partial class ConnectionEditorViewModel : ViewModelBase
{
    private readonly IUseCaseRunner _useCases;
    private readonly IFileDialogService _files;
    private readonly Func<ConnectionProfileDto, Task> _saved;
    private readonly Action _cancelled;
    private readonly ConnectionProfileDto? _existing;
    private IReadOnlyList<ConnectorDto> _connectors = [];

    /// <summary>Creates the form.</summary>
    public ConnectionEditorViewModel(
        IUseCaseRunner useCases,
        IFileDialogService files,
        Func<ConnectionProfileDto, Task> saved,
        Action cancelled,
        ConnectionProfileDto? existing = null)
    {
        _existing = existing;
        _useCases = useCases;
        _files = files;
        _saved = saved;
        _cancelled = cancelled;
        Environments = [.. Enum.GetNames<EnvironmentKind>().Select(n => new ChoiceItem(n, EnvironmentLabels.Label(n)))];
        _selectedEnvironment = Environments[0];
    }

    /// <summary>Connectors to choose from.</summary>
    public ObservableCollection<ChoiceItem> Connectors { get; } = [];

    /// <summary>Environments to choose from.</summary>
    public IReadOnlyList<ChoiceItem> Environments { get; }

    /// <summary>Authentication kinds of the selected connector.</summary>
    public ObservableCollection<ChoiceItem> Authentications { get; } = [];

    /// <summary>Connection name.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Selected connector.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedConnector;

    /// <summary>Selected environment.</summary>
    [ObservableProperty]
    private ChoiceItem _selectedEnvironment;

    /// <summary>Selected authentication kind.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCredentials))]
    [NotifyPropertyChangedFor(nameof(ShowSecret))]
    [NotifyPropertyChangedFor(nameof(ShowPort), nameof(IsFileConnector), nameof(EndpointText), nameof(DefaultPortText), nameof(ShowDuckDbHint))]
    private ChoiceItem? _selectedAuthentication;

    /// <summary>Whether the connector is a server (file-based connectors have no port).</summary>
    public bool ShowPort => SelectedConnector is not null && !IsFileConnector && !ShowSources;

    /// <summary>Whether the database is a file on this computer, chosen with "Browse".</summary>
    public bool IsFileConnector => SelectedConnector is { } c && FileConnectors.Contains(c.Value) && !IsDuckDbServer;

    // DuckDB with user and password is a server reached over the network (ADR-MDA-065).
    private bool IsDuckDbServer => SelectedConnector?.Value == "duckdb" && SelectedAuthentication?.Value == nameof(AuthenticationKind.UsernamePassword);

    /// <summary>Whether to say how a DuckDB server is reached.</summary>
    public bool ShowDuckDbHint => SelectedConnector?.Value == "duckdb" && !IsDuckDbServer;

    /// <summary>How a DuckDB server is reached.</summary>
    public string DuckDbHintText => Strings.EditorDuckDbServerHint;

    /// <summary>Hint with the default port of the selected connector.</summary>
    public string? DefaultPortText => IsDuckDbServer ? Strings.Format(Strings.EditorPortDefault, 5432)
        : SelectedConnector is { } c && DefaultPorts.TryGetValue(c.Value, out var p) ? Strings.Format(Strings.EditorPortDefault, p)
        : null;

    /// <summary>Host, address or file path.</summary>
    [ObservableProperty]
    private string _endpoint = string.Empty;

    /// <summary>Server port; blank uses the connector default.</summary>
    [ObservableProperty]
    private string _port = string.Empty;

    /// <summary>Database or catalog.</summary>
    [ObservableProperty]
    private string _database = string.Empty;

    /// <summary>User name.</summary>
    [ObservableProperty]
    private string _userName = string.Empty;

    /// <summary>Folder the connection is listed under.</summary>
    [ObservableProperty]
    private string _group = string.Empty;

    /// <summary>Whether the stored password is deleted on save (editing only).</summary>
    [ObservableProperty]
    private bool _clearSecret;

    /// <summary>Password; cleared as soon as it is saved.</summary>
    [ObservableProperty]
    private string _secret = string.Empty;

    /// <summary>Whether the connection is read-only (RF-MDA-004).</summary>
    [ObservableProperty]
    private bool _readOnly;

    /// <summary>Whether TLS is required.</summary>
    [ObservableProperty]
    private bool _requireTls = true;

    /// <summary>Validation or save error.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    /// <summary>Whether user name and password apply.</summary>
    public bool ShowCredentials => SelectedAuthentication is { Value: not nameof(AuthenticationKind.None) and not nameof(AuthenticationKind.Integrated) };

    /// <summary>Whether the password applies: a cloud identity issues its own token, so there is no password to keep.</summary>
    public bool ShowSecret => ShowCredentials && SelectedAuthentication is not { Value: nameof(AuthenticationKind.ExternalIdentity) };

    /// <summary>The options the selected connector declares, one row each. Never secrets.</summary>
    public ObservableCollection<DriverPropertyViewModel> DriverProperties { get; } = [];

    /// <summary>Whether the selected connector declares options.</summary>
    public bool ShowOptions => OptionKeys.Count > 0;

    /// <summary>Whether the first step, choosing the kind of database, is showing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowFormStep))]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    private bool _showTypeStep;

    /// <summary>Whether the second step, the data of the connection, is showing.</summary>
    public bool ShowFormStep => !ShowTypeStep;

    /// <summary>Whether "Back" leads to the choice of the kind of database: only for new connections.</summary>
    public bool CanGoBack => _existing is null && !ShowTypeStep;

    /// <summary>Result of the last test.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTestResult))]
    private string? _testResult;

    /// <summary>Whether the last test failed.</summary>
    [ObservableProperty]
    private bool _testFailed;

    /// <summary>Whether <see cref="TestResult"/> is set.</summary>
    public bool HasTestResult => TestResult is not null;

    /// <summary>Name of the selected kind of database.</summary>
    public string SelectedConnectorName => SelectedConnector?.Label ?? string.Empty;

    private IReadOnlyList<string> OptionKeys =>
        _connectors.FirstOrDefault(c => c.Id == SelectedConnector?.Value)?.ProviderOptionKeys ?? [];

    [RelayCommand]
    private void Next()
    {
        if (SelectedConnector is not null)
        {
            ShowTypeStep = false;
        }
    }

    [RelayCommand]
    private void Back()
    {
        Message = null;
        TestResult = null;
        ShowTypeStep = true;
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task TestAsync()
    {
        TestResult = null;
        TestFailed = false;
        Message = Validate(requireName: false);
        if (Message is not null)
        {
            return;
        }

        TestResult = Strings.ConnectionsTesting;
        if (!await CheckHostKeyAsync())
        {
            return;
        }

        var request = NewRequest();
        var existing = _existing is not null && !ClearSecret && ShowSecret ? _existing.Id : (Guid?)null;
        var result = await _useCases.RunAsync<ITestConnectionSettingsUseCase, Result<ConnectionTestDto>>(
            uc => uc.ExecuteAsync(request, existing, CancellationToken.None));
        TestFailed = result.IsFailure || !result.Value.Succeeded;
        TestResult = result.IsFailure ? Messages.Translate(result.Error.Message)
            : !result.Value.Succeeded ? Strings.Format(Strings.ConnectionsTestFailed, Services.ErrorTexts.Describe(result.Value.ErrorCode, result.Value.ErrorMessage))
            : Strings.Format(Strings.ConnectionsTestOk, result.Value.ServerIdentity, result.Value.ServerVersion, result.Value.LatencyMilliseconds);
    }

    /// <summary>Whether <see cref="Message"/> is set.</summary>
    public bool HasMessage => Message is not null;

    /// <summary>Whether the form edits a saved connection.</summary>
    public bool IsEditMode => _existing is not null;

    /// <summary>Whether the edited connection has a stored password that a blank field keeps.</summary>
    public bool HasStoredSecret => _existing?.HasStoredSecret == true;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Labels.</summary>
    public string TitleText => IsEditMode ? Strings.EditorEditTitle : Strings.EditorTitle;

    /// <summary>Label.</summary>
    public string NameText => Strings.EditorName;

    /// <summary>Label.</summary>
    public string EnvironmentText => Strings.EditorEnvironment;

    /// <summary>Label.</summary>
    public string AuthenticationText => Strings.EditorAuthentication;

    /// <summary>Label.</summary>
    public string EndpointText => IsFileConnector ? Strings.EditorFile : ShowSources ? Strings.EditorDataSource : Strings.EditorHostName;

    /// <summary>Label.</summary>
    public string BrowseText => Strings.EditorBrowse;

    /// <summary>Label.</summary>
    public string PortText => Strings.EditorPort;

    /// <summary>Label.</summary>
    public string DatabaseText => IsRedis ? Strings.EditorRedisDatabase : Strings.EditorDatabase;

    /// <summary>Hint of the database field.</summary>
    public string? DatabaseHint => IsRedis ? Strings.EditorRedisDatabaseHint : null;

    /// <summary>What is said when a name is typed where only a number counts.</summary>
    public string DatabaseIgnoredText => Strings.EditorRedisNameIgnored;

    /// <summary>Whether what was typed as database will be ignored.</summary>
    public bool IsDatabaseIgnored => IsRedis && Database.Trim() is { Length: > 0 } text && !text.All(char.IsAsciiDigit);

    private bool IsRedis => SelectedConnector?.Value is "redis" or "valkey";

    partial void OnDatabaseChanged(string value) => OnPropertyChanged(nameof(IsDatabaseIgnored));

    /// <summary>Label.</summary>
    public string UserNameText => Strings.EditorUserName;

    /// <summary>Label.</summary>
    public string SecretText => Strings.EditorSecret;

    /// <summary>Label.</summary>
    public string SecretHintText => HasStoredSecret ? Strings.EditorKeepSecretHint : Strings.EditorSecretHint;

    /// <summary>Label.</summary>
    public string ClearSecretText => Strings.EditorClearSecret;

    /// <summary>Label.</summary>
    public string GroupText => Strings.EditorGroup;

    /// <summary>Label.</summary>
    public string ReadOnlyText => Strings.EditorReadOnly;

    /// <summary>Label.</summary>
    public string RequireTlsText => Strings.EditorRequireTls;

    /// <summary>Label.</summary>
    public string SaveText => Strings.WizardFinish;

    /// <summary>Label.</summary>
    public string ChooseTypeText => Strings.WizardChooseType;

    /// <summary>Label.</summary>
    public string NextText => Strings.WizardNext;

    /// <summary>Label.</summary>
    public string BackText => Strings.WizardBack;

    /// <summary>Label.</summary>
    public string TestText => Strings.ConnectionsTest;

    /// <summary>Label.</summary>
    public string MainTabText => Strings.WizardMain;

    /// <summary>Label.</summary>
    public string AdvancedTabText => Strings.WizardAdvanced;

    /// <summary>Label.</summary>
    public string DriverTabText => Strings.WizardDriver;

    /// <summary>Label.</summary>
    public string CancelText => Strings.EditorCancel;
#pragma warning restore CA1822

    /// <summary>Loads the connectors.</summary>
    public async Task InitializeAsync()
    {
        _connectors = await _useCases.RunAsync<IListConnectorsUseCase, IReadOnlyList<ConnectorDto>>(uc => Task.FromResult(uc.Execute()));
        Connectors.Clear();
        foreach (var connector in _connectors)
        {
            Connectors.Add(new ChoiceItem(connector.Id, connector.DisplayName));
        }

        if (_existing is null)
        {
            SelectedConnector = Connectors.FirstOrDefault();
            ShowTypeStep = true;
            return;
        }

        var choice = Connectors.FirstOrDefault(c => c.Value == _existing.ConnectorId);
        if (choice is null)
        {
            // The connector is no longer offered; the profile still shows what it uses.
            choice = new ChoiceItem(_existing.ConnectorId, _existing.ConnectorId);
            Connectors.Add(choice);
        }

        SelectedConnector = choice;
        Name = _existing.Name;
        SelectedEnvironment = Environments.FirstOrDefault(e => e.Value == _existing.Environment) ?? Environments[0];
        SelectedAuthentication = Authentications.FirstOrDefault(a => a.Value == _existing.Authentication) ?? SelectedAuthentication;
        (Endpoint, Port) = SplitEndpoint(_existing.Endpoint);
        Database = _existing.DatabaseOrCatalog ?? string.Empty;
        UserName = _existing.UserName ?? string.Empty;
        Group = _existing.Group ?? string.Empty;
        ReadOnly = _existing.ReadOnly;
        RequireTls = _existing.RequireTls;
        LoadTls(_existing);
        LoadRoute(_existing);
        foreach (var row in DriverProperties)
        {
            row.Value = _existing.ProviderOptions?.FirstOrDefault(o => string.Equals(o.Key, row.Key, StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;
        }

        LoadDialect(_existing.ProviderOptions?.FirstOrDefault(o => string.Equals(o.Key, DialectOption, StringComparison.OrdinalIgnoreCase)).Value);
    }

    partial void OnSelectedConnectorChanged(ChoiceItem? value)
    {
        OnPropertyChanged(nameof(ShowPort));
        OnPropertyChanged(nameof(IsFileConnector));
        OnPropertyChanged(nameof(DatabaseText));
        OnPropertyChanged(nameof(DatabaseHint));
        OnPropertyChanged(nameof(ShowDuckDbHint));
        OnPropertyChanged(nameof(IsDatabaseIgnored));
        OnPropertyChanged(nameof(EndpointText));
        OnPropertyChanged(nameof(DefaultPortText));
        Authentications.Clear();
        var connector = _connectors.FirstOrDefault(c => c.Id == value?.Value);
        foreach (var kind in connector?.AuthenticationKinds ?? [])
        {
            Authentications.Add(new ChoiceItem(kind, AuthenticationLabel(kind)));
        }

        SelectedAuthentication = Authentications.FirstOrDefault();
        DriverProperties.Clear();
        foreach (var key in OptionKeys.Where(k => k != DialectOption))
        {
            DriverProperties.Add(new DriverPropertyViewModel(key));
        }

        OnPropertyChanged(nameof(ShowOptions));
        OnPropertyChanged(nameof(SelectedConnectorName));
        ResetTls();
        ResetRoute();
        ResetSources();
        DismissHostKey();
        TestResult = null;
    }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        var path = await _files.PickDatabaseFileAsync();
        if (path is not null)
        {
            Endpoint = path;
            if (string.IsNullOrWhiteSpace(Name))
            {
                Name = Path.GetFileNameWithoutExtension(path);
            }
        }
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task SaveAsync()
    {
        Message = Validate();
        TestResult = null;
        if (Message is not null)
        {
            return;
        }

        var result = _existing is null ? await CreateAsync() : await UpdateAsync(_existing);
        if (result.IsFailure)
        {
            Message = Strings.Format(Strings.EditorSaveFailed, Messages.Translate(result.Error.Message));
            return;
        }

        Secret = string.Empty;
        RouteSecret = string.Empty;
        ProxySecret = string.Empty;
        await _saved(result.Value);
    }

    private Task<Result<ConnectionProfileDto>> CreateAsync()
    {
        var request = NewRequest();
        return _useCases.RunAsync<ICreateConnectionUseCase, Result<ConnectionProfileDto>>(
            uc => uc.ExecuteAsync(request, CancellationToken.None));
    }

    private CreateConnectionRequest NewRequest() => new(
        Name.Trim(),
        SelectedConnector!.Value,
        SelectedEnvironment.Value,
        SelectedAuthentication?.Value ?? nameof(AuthenticationKind.None),
        ComposeEndpoint(),
        NullIfBlank(Database),
        ShowCredentials ? NullIfBlank(UserName) : null,
        ShowSecret && Secret.Length > 0 ? Secret : null,
        ReadOnly,
        SavedRequireTls,
        ConnectTimeoutSeconds: _existing?.ConnectTimeoutSeconds ?? 15,
        NullIfBlank(Group),
        ParseOptions(),
        ComposeRoute(),
        TypedRouteSecret,
        TypedProxySecret);

    private Task<Result<ConnectionProfileDto>> UpdateAsync(ConnectionProfileDto existing)
    {
        // Without credentials (no password authentication) a stored password has no use.
        var secret = !ShowSecret ? (existing.HasStoredSecret ? SecretUpdate.Clear : SecretUpdate.Keep)
            : Secret.Length > 0 ? SecretUpdate.Replace
            : ClearSecret ? SecretUpdate.Clear
            : SecretUpdate.Keep;
        var request = new UpdateConnectionRequest(
            existing.Id,
            Name.Trim(),
            SelectedEnvironment.Value,
            SelectedAuthentication?.Value ?? nameof(AuthenticationKind.None),
            ComposeEndpoint(),
            NullIfBlank(Database),
            ShowCredentials ? NullIfBlank(UserName) : null,
            secret,
            secret == SecretUpdate.Replace ? Secret : null,
            ReadOnly,
            SavedRequireTls,
            existing.ConnectTimeoutSeconds,
            NullIfBlank(Group),
            ParseOptions(),
            ComposeRoute(),
            RouteSecretChange,
            TypedRouteSecret,
            ProxySecretChange,
            TypedProxySecret);
        return _useCases.RunAsync<IUpdateConnectionUseCase, Result<ConnectionProfileDto>>(
            uc => uc.ExecuteAsync(request, CancellationToken.None));
    }

    [RelayCommand]
    private void Cancel()
    {
        Secret = string.Empty;
        RouteSecret = string.Empty;
        ProxySecret = string.Empty;
        _cancelled();
    }

    private string? Validate(bool requireName = true) =>
        requireName && string.IsNullOrWhiteSpace(Name) ? Strings.EditorNameRequired
        : SelectedConnector is null ? Strings.EditorConnectorRequired
        : string.IsNullOrWhiteSpace(Endpoint) ? (IsFileConnector ? Strings.EditorFileRequired : Strings.EditorHostRequired)
        : ShowPort && Port.Trim().Length > 0 && !(int.TryParse(Port.Trim(), out var port) && port is >= 1 and <= 65535) ? Strings.EditorPortInvalid
        : ValidateRoute();

    /// <summary>The options the user filled in.</summary>
    private Dictionary<string, string> ParseOptions()
    {
        var options = DriverProperties
            .Where(p => !string.IsNullOrWhiteSpace(p.Value))
            .ToDictionary(p => p.Key, p => p.Value.Trim(), StringComparer.OrdinalIgnoreCase);
        AddDialectOption(options);
        AddTlsOptions(options);
        return options;
    }

    private static readonly HashSet<string> FileConnectors = ["sqlite", "duckdb"];

    private static readonly Dictionary<string, int> DefaultPorts = new()
    {
        ["postgresql"] = 5432,
        ["sqlserver"] = 1433,
        ["mysql"] = 3306,
        ["mariadb"] = 3306,
        ["oracle"] = 1521,
        ["firebird"] = 3050,
        ["db2"] = 50000,
        ["couchdb"] = 5984,
        ["couchbase"] = 8091,
        ["dynamodb"] = 8000,
        ["cosmosdb"] = 443,
        ["cassandra"] = 9042,
        ["mongodb"] = 27017,
        ["redis"] = 6379,
        ["valkey"] = 6379,
        ["aurora-postgresql"] = 5432,
        ["alloydb"] = 5432,
        ["aurora-dsql"] = 5432,
        ["cloudsql-postgresql"] = 5432,
        ["aurora-mysql"] = 3306,
        ["cloudsql-mysql"] = 3306,
        ["singlestore"] = 3306,
        ["azure-sql"] = 1433,
        ["azure-sql-mi"] = 1433,
        ["cloudsql-sqlserver"] = 1433,
        ["ferretdb"] = 27017,
    };

    /// <summary>Joins host and port into the <c>host:port</c> the connectors read.</summary>
    private string ComposeEndpoint()
    {
        var host = Endpoint.Trim();
        var port = Port.Trim();
        if (!ShowPort || port.Length == 0)
        {
            return host;
        }

        // A bare IPv6 address needs brackets before a port.
        return host.Contains(':', StringComparison.Ordinal) && !host.StartsWith('[') ? $"[{host}]:{port}" : $"{host}:{port}";
    }

    /// <summary>Splits a saved <c>host:port</c> back into the two fields (a bare IPv6 address stays whole).</summary>
    private static (string Host, string Port) SplitEndpoint(string endpoint)
    {
        var value = endpoint.Trim();
        if (value.StartsWith('['))
        {
            var close = value.IndexOf("]:", StringComparison.Ordinal);
            return close > 0 && int.TryParse(value[(close + 2)..], out _) ? (value[1..close], value[(close + 2)..]) : (endpoint, string.Empty);
        }

        var colon = value.LastIndexOf(':');
        return colon > 0 && value.IndexOf(':', StringComparison.Ordinal) == colon && int.TryParse(value[(colon + 1)..], out _)
            ? (value[..colon], value[(colon + 1)..])
            : (endpoint, string.Empty);
    }

    private static string? NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string AuthenticationLabel(string name) => name switch
    {
        nameof(AuthenticationKind.None) => Strings.AuthenticationNone,
        nameof(AuthenticationKind.UsernamePassword) => Strings.AuthenticationUsernamePassword,
        nameof(AuthenticationKind.Integrated) => Strings.AuthenticationIntegrated,
        nameof(AuthenticationKind.Certificate) => Strings.AuthenticationCertificate,
        nameof(AuthenticationKind.Token) => Strings.AuthenticationToken,
        nameof(AuthenticationKind.ExternalIdentity) => Strings.AuthenticationExternalIdentity,
        _ => name,
    };
}

/// <summary>One option the connector accepts.</summary>
public sealed partial class DriverPropertyViewModel(string key) : ViewModelBase
{
    /// <summary>Option name.</summary>
    public string Key { get; } = key;

    /// <summary>Value typed; blank leaves the connector default.</summary>
    [ObservableProperty]
    private string _value = string.Empty;
}
