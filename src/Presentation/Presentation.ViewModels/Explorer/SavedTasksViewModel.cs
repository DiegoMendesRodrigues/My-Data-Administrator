using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Tasks;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>A kind of task, with its label.</summary>
/// <param name="Kind">The kind.</param>
public sealed record SavedTaskKindChoice(SavedTaskKind Kind)
{
    /// <summary>Label.</summary>
    public string Label => Kind == SavedTaskKind.Script ? Strings.CatalogTaskScript : Strings.CatalogTaskBackup;
}

/// <summary>The saved tasks of a connection (ADR-MDA-071): kept, opened on demand and deleted; nothing runs by itself.</summary>
public sealed partial class SavedTasksViewModel : ViewModelBase
{
    private readonly IUseCaseRunner _runner;

    [ObservableProperty]
    private SavedTaskDto? _selected;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _content = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ContentLabel))]
    private SavedTaskKindChoice _kind;

    [ObservableProperty]
    private string _status = string.Empty;

    internal SavedTasksViewModel(IUseCaseRunner runner, SessionWorkspaceViewModel workspace)
    {
        _runner = runner;
        Workspace = workspace;
        _kind = Kinds[0];
    }

    /// <summary>The session.</summary>
    public SessionWorkspaceViewModel Workspace { get; }

    /// <summary>Kinds of task.</summary>
    public IReadOnlyList<SavedTaskKindChoice> Kinds { get; } = [new(SavedTaskKind.Script), new(SavedTaskKind.Backup)];

    /// <summary>The tasks.</summary>
    public ObservableCollection<SavedTaskDto> Tasks { get; } = [];

    /// <summary>Label of the text of the task.</summary>
    public string ContentLabel => Kind.Kind == SavedTaskKind.Script ? Strings.CatalogTaskText : Strings.CatalogTaskPath;

    partial void OnSelectedChanged(SavedTaskDto? value)
    {
        if (value is not null)
        {
            Name = value.Name;
            Content = value.Content;
            Kind = Kinds.First(k => k.Kind == value.Kind);
            Status = string.Empty;
        }
    }

    /// <summary>Reads the tasks.</summary>
    public async Task LoadAsync()
    {
        var connection = Workspace.Profile.Id;
        var list = await _runner.RunAsync<ISavedTaskUseCases, Result<IReadOnlyList<SavedTaskDto>>>(u => u.ListAsync(connection, CancellationToken.None));
        Tasks.Clear();
        if (list.IsFailure)
        {
            Status = Messages.Translate(list.Error?.Message) ?? string.Empty;
            return;
        }

        foreach (var task in list.Value)
        {
            Tasks.Add(task);
        }
    }

    /// <summary>Starts a new task.</summary>
    [RelayCommand]
    public void New()
    {
        Selected = null;
        Name = string.Empty;
        Content = string.Empty;
        Status = string.Empty;
    }

    /// <summary>Saves the form, as a new task or over the selected one.</summary>
    [RelayCommand]
    public async Task SaveAsync()
    {
        var task = new SavedTaskDto(Selected?.Id ?? Guid.Empty, Workspace.Profile.Id, Name, Kind.Kind, Content);
        var saved = await _runner.RunAsync<ISavedTaskUseCases, Result<SavedTaskDto>>(u => u.SaveAsync(task, CancellationToken.None));
        if (saved.IsFailure)
        {
            Status = Messages.Translate(saved.Error?.Message) ?? string.Empty;
            return;
        }

        await LoadAsync();
        Selected = Tasks.FirstOrDefault(t => t.Id == saved.Value.Id);
    }

    /// <summary>Writes the script of the task as a file of the open project, never over one that exists (ADR-MDA-085).</summary>
    [RelayCommand]
    public async Task SaveToProjectAsync()
    {
        if (Kind.Kind != SavedTaskKind.Script || string.IsNullOrWhiteSpace(Name))
        {
            Status = Strings.TaskToProjectNeeds;
            return;
        }

        var active = await _runner.RunAsync<IProjectUseCases, Result<Guid?>>(u => u.GetActiveAsync(CancellationToken.None));
        if (active.IsFailure || active.Value is not { } project)
        {
            Status = Strings.GitNoProject;
            return;
        }

        var invalid = System.IO.Path.GetInvalidFileNameChars();
        var name = string.Concat(Name.Trim().Select(c => invalid.Contains(c) ? '_' : c));
        var path = $"Scripts/{name}.sql";
        var created = await _runner.RunAsync<IProjectFileUseCases, Result<Unit>>(async u =>
        {
            await u.CreateFolderAsync(project, "Scripts", CancellationToken.None);
            return await u.CreateFileAsync(project, path, CancellationToken.None);
        });
        var full = created.IsSuccess
            ? await _runner.RunAsync<IProjectFileUseCases, Result<string>>(u => u.ResolveAsync(project, path, CancellationToken.None))
            : Result<string>.Failure(created.Error!);
        if (full.IsFailure)
        {
            Status = ErrorTexts.Describe(full.Error!.Code, full.Error.Message);
            return;
        }

        var written = await ScriptFileStore.WriteAsync(full.Value, Content, ScriptEncoding.Default, CancellationToken.None);
        Status = written.IsFailure ? Messages.Translate(written.Error!.Message) : Strings.Format(Strings.TaskSavedToProject, path);
    }

    /// <summary>Removes the selected task.</summary>
    [RelayCommand]
    public async Task DeleteAsync()
    {
        if (Selected is not { } task)
        {
            return;
        }

        var id = task.Id;
        var deleted = await _runner.RunAsync<ISavedTaskUseCases, Result<Unit>>(u => u.DeleteAsync(id, CancellationToken.None));
        if (deleted.IsFailure)
        {
            Status = Messages.Translate(deleted.Error?.Message) ?? string.Empty;
            return;
        }

        New();
        await LoadAsync();
    }
}
