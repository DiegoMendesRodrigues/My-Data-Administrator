using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>
/// "Paste" of a copied table (ADR-MDA-062): the name of the new table, with or without the rows. The script is shown first and
/// only the confirmation of that script runs it.
/// </summary>
public sealed partial class PasteTableViewModel : ViewModelBase
{
    private readonly IUseCaseRunner _useCases;
    private readonly SessionWorkspaceViewModel _workspace;
    private readonly MetadataNodeViewModel? _schema;
    private readonly SchemaTable _source;
    private string? _token;

    internal PasteTableViewModel(IUseCaseRunner useCases, SessionWorkspaceViewModel workspace, MetadataNodeViewModel? schema, SchemaTable source)
    {
        _useCases = useCases;
        _workspace = workspace;
        _schema = schema;
        _source = source;
        var name = source.Name + "_copy";
        var taken = (schema?.Children ?? workspace.Objects).Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var i = 2; taken.Contains(name); i++)
        {
            name = $"{source.Name}_copy{i}";
        }

        _name = name;
    }

    /// <summary>What is being copied.</summary>
    public string Source => Strings.Format(Strings.PasteTableSource, _source.Name);

    /// <summary>Name of the new table.</summary>
    [ObservableProperty]
    private string _name;

    /// <summary>Whether the rows are copied too.</summary>
    [ObservableProperty]
    private bool _withData;

    /// <summary>The script of what is chosen.</summary>
    [ObservableProperty]
    private string _script = string.Empty;

    /// <summary>The message about the last action.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether the script shown can be run.</summary>
    [ObservableProperty]
    private bool _canPaste;

    partial void OnNameChanged(string value) => Forget();

    partial void OnWithDataChanged(bool value) => Forget();

    private void Forget()
    {
        _token = null;
        CanPaste = false;
        Script = string.Empty;
    }

    private CreateTableRequest Request(string? token) =>
        new(_workspace.Session.SessionId.Value, new CopyTableChange(_source, Name.Trim(), WithData), token);

    /// <summary>Shows the script of what is chosen.</summary>
    public async Task PreviewAsync()
    {
        Forget();
        var request = Request(null);
        var preview = await _useCases.RunAsync<ITableDesignUseCases, Result<SyncPreviewDto>>(u => u.PreviewAsync(request, CancellationToken.None));
        if (preview.IsFailure)
        {
            Status = ErrorTexts.Describe(preview.Error!.Code, preview.Error.Message);
            return;
        }

        var script = preview.Value.Plan.Script;
        Script = string.Join("\n\n", script.Statements.Select(s => s.Text + ";"));
        _token = preview.Value.Confirmation?.Token;
        CanPaste = _token is not null && preview.Value.Blocked is null;
        var messages = script.Notes.Select(n => n.Message).ToList();
        if (_workspace.IsReadOnly)
        {
            messages.Insert(0, Strings.DesignerReadOnly);
        }

        Status = messages.Count > 0 ? string.Join('\n', messages) : null;
    }

    /// <summary>Runs the script shown; returns whether the table was created.</summary>
    public async Task<bool> PasteAsync()
    {
        if (_token is not { } token)
        {
            return false;
        }

        var request = Request(token);
        Forget();
        var result = await _useCases.RunAsync<ITableDesignUseCases, Result<SyncResultDto>>(u => u.ExecuteAsync(request, CancellationToken.None));
        if (result.IsFailure)
        {
            Status = ErrorTexts.Describe(result.Error!.Code, result.Error.Message);
            return false;
        }

        if (result.Value.Status == SyncStatus.Applied || result.Value.StepsApplied > 0)
        {
            await (_schema?.ReloadChildrenAsync() ?? _workspace.RefreshObjectsAsync());
        }

        Status = result.Value.Status == SyncStatus.Applied ? null : result.Value.Message;
        return result.Value.Status == SyncStatus.Applied;
    }
}
