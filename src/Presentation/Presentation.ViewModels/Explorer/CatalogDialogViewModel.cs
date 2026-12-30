using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>A property line, with its label.</summary>
/// <param name="Label">Name shown.</param>
/// <param name="Value">What the server said.</param>
public sealed record CatalogPropertyLine(string Label, string Value);

/// <summary>A value of the form of an action.</summary>
public sealed partial class CatalogFieldViewModel : ViewModelBase
{
    /// <summary>Text typed or chosen.</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>Whether a yes-or-no is yes.</summary>
    [ObservableProperty]
    private bool _isChecked;

    internal CatalogFieldViewModel(CatalogParameter parameter)
    {
        Parameter = parameter;
        _text = parameter.Default ?? string.Empty;
        _isChecked = parameter.Default == "true";
    }

    /// <summary>What the connector asks for.</summary>
    public CatalogParameter Parameter { get; }

    /// <summary>Label.</summary>
    public string Label => Strings.Catalog("Field_" + Parameter.Name, Parameter.Name);

    /// <summary>A text box.</summary>
    public bool IsText => Parameter.Type is not (CatalogParameterType.Choice or CatalogParameterType.Boolean or CatalogParameterType.Secret);

    /// <summary>A password box.</summary>
    public bool IsSecret => Parameter.Type == CatalogParameterType.Secret;

    /// <summary>A list.</summary>
    public bool IsChoice => Parameter.Type == CatalogParameterType.Choice;

    /// <summary>A check box.</summary>
    public bool IsBoolean => Parameter.Type == CatalogParameterType.Boolean;

    /// <summary>The values of a list.</summary>
    public IReadOnlyList<string> Choices => Parameter.Choices ?? [];

    internal string Value => IsBoolean ? (IsChecked ? "true" : "false") : Text;
}

/// <summary>An action offered for the object.</summary>
/// <param name="Action">What the connector declares.</param>
public sealed record CatalogActionChoice(CatalogAction Action)
{
    /// <summary>Button text.</summary>
    public string Label => Strings.Catalog("Action_" + Action.Kind, Action.Kind.ToString());
}

/// <summary>
/// The properties and definition of an object of the catalog, and its actions: form, script preview and confirmation
/// (ADR-MDA-071). Without an item it is the form that creates one.
/// </summary>
public sealed partial class CatalogDialogViewModel : ViewModelBase
{
    private readonly IUseCaseRunner _runner;
    private readonly Guid _sessionId;
    private readonly CatalogFolderViewModel _folder;
    private readonly CatalogItem? _item;
    private string? _token;
    private IReadOnlyDictionary<string, string>? _previewed;

    [ObservableProperty]
    private string _definition = string.Empty;

    [ObservableProperty]
    private string _script = string.Empty;

    [ObservableProperty]
    private string _status = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasForm))]
    [NotifyPropertyChangedFor(nameof(RunsHere))]
    private CatalogActionChoice? _selected;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private bool _canRun;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand))]
    private bool _isBusy;

    /// <summary>Whether the previewed text is only to be copied.</summary>
    [ObservableProperty]
    private bool _canCopy;

    internal CatalogDialogViewModel(IUseCaseRunner runner, CatalogFolderViewModel folder, CatalogItem? item)
    {
        _runner = runner;
        _folder = folder;
        _item = item;
        _sessionId = folder.Workspace.Session.SessionId.Value;
        Title = item is null ? folder.Name : folder.Name + ": " + item.Name;
        Properties = item is null
            ? []
            : [.. item.Properties.Where(p => p.Name != "definition" && !string.IsNullOrEmpty(p.Value))
                .Select(p => new CatalogPropertyLine(Strings.Catalog("Col_" + p.Name, p.Name.Replace('_', ' ')), p.Value!))];
        Actions = [.. folder.Folder.Actions
            .Where(a => a.OnItem == (item is not null) && !folder.Workspace.IsReadOnly && Applies(a.Kind, item?.Enabled))
            .Select(a => new CatalogActionChoice(a))];
        if (item is null && Actions.Count > 0)
        {
            Choose(Actions[0]);
        }
    }

    /// <summary>Window title.</summary>
    public string Title { get; }

    /// <summary>Whether it shows an object.</summary>
    public bool HasItem => _item is not null;

    /// <summary>Whether a form of an action is open.</summary>
    public bool HasForm => Selected is not null;

    /// <summary>Whether the chosen action runs in the application.</summary>
    public bool RunsHere => Selected is { Action.CopyOnly: false };

    /// <summary>What the server said of the object.</summary>
    public IReadOnlyList<CatalogPropertyLine> Properties { get; }

    /// <summary>Actions for the object.</summary>
    public IReadOnlyList<CatalogActionChoice> Actions { get; }

    /// <summary>Values of the chosen action.</summary>
    public ObservableCollection<CatalogFieldViewModel> Fields { get; } = [];

    /// <summary>Raised when an action ran and the window should close.</summary>
    public event EventHandler? Applied;

    /// <summary>Reads the definition of the object.</summary>
    public async Task LoadAsync()
    {
        if (_item is null)
        {
            return;
        }

        var id = _sessionId;
        var kind = _folder.Folder.Kind;
        var key = _item.Key;
        var read = await _runner.RunAsync<ICatalogUseCases, Result<string?>>(u => u.GetDefinitionAsync(id, kind, key, CancellationToken.None));
        Definition = read.IsSuccess ? read.Value ?? Strings.CatalogNoDefinition : Messages.Translate(read.Error?.Message) ?? string.Empty;
    }

    /// <summary>Opens the form of an action.</summary>
    [RelayCommand]
    public void Choose(CatalogActionChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        Selected = choice;
        Fields.Clear();
        foreach (var parameter in choice.Action.Parameters)
        {
            var field = new CatalogFieldViewModel(parameter);
            field.PropertyChanged += (_, _) => Invalidate();
            Fields.Add(field);
        }

        Invalidate();
        Status = choice.Action.Destructive ? Strings.CatalogDestructive : string.Empty;
    }

    private bool NotBusy() => !IsBusy;

    private bool Ready() => CanRun && !IsBusy;

    /// <summary>Shows the statement that would run.</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    public async Task PreviewAsync()
    {
        if (Selected is null)
        {
            return;
        }

        var request = Request(Values(), null);
        IsBusy = true;
        var preview = await _runner.RunAsync<ICatalogUseCases, Result<CatalogPreviewDto>>(u => u.PreviewAsync(request, CancellationToken.None));
        IsBusy = false;
        if (preview.IsFailure)
        {
            Invalidate();
            Status = Messages.Translate(preview.Error?.Message) ?? string.Empty;
            return;
        }

        var value = preview.Value;
        Script = value.Script;
        _token = value.Confirmation?.Token;
        _previewed = request.Values;
        CanRun = _token is not null;
        CanCopy = value.CopyOnly;
        Status = value.CopyOnly ? Strings.CatalogCopyOnly
            : value.Blocked ? Strings.CatalogBlocked
            : string.Join(' ', new[] { value.Production ? Strings.CatalogProduction : null, value.Destructive ? Strings.CatalogDestructive : null }.OfType<string>());
    }

    /// <summary>Runs the previewed statement.</summary>
    [RelayCommand(CanExecute = nameof(Ready))]
    public async Task RunAsync()
    {
        if (Selected is null || _token is null || _previewed is null)
        {
            return;
        }

        var request = Request(_previewed, _token);
        IsBusy = true;
        var result = await _runner.RunAsync<ICatalogUseCases, Result<CatalogResultDto>>(u => u.ExecuteAsync(request, CancellationToken.None));
        IsBusy = false;
        if (result.IsSuccess && result.Value.Applied)
        {
            Status = Strings.CatalogDone;
            await _folder.ReloadAsync();
            Applied?.Invoke(this, EventArgs.Empty);
            return;
        }

        // The token was used or expired: preview again before trying again.
        Invalidate();
        Status = result.IsSuccess ? result.Value.Message ?? string.Empty : Messages.Translate(result.Error?.Message) ?? string.Empty;
    }

    private static bool Applies(CatalogActionKind kind, bool? enabled) => kind switch
    {
        CatalogActionKind.Enable => enabled != true,
        CatalogActionKind.Disable => enabled != false,
        _ => true,
    };

    private void Invalidate()
    {
        _token = null;
        _previewed = null;
        CanRun = false;
        CanCopy = false;
        Script = string.Empty;
    }

    private Dictionary<string, string> Values() => Fields.ToDictionary(f => f.Parameter.Name, f => f.Value, StringComparer.Ordinal);

    private CatalogActionRequest Request(IReadOnlyDictionary<string, string> values, string? token) =>
        new(_sessionId, _folder.Folder.Kind, Selected!.Action.Kind, _item?.Key, values, token);
}
