using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Projects;

/// <summary>
/// The "Projeto" tab of the left panel (ADR-MDA-085): the active project, its files and its connections. It sends the project id
/// and relative paths to the use cases, never a folder.
/// </summary>
public sealed partial class ProjectPanelViewModel(
    IUseCaseRunner useCases, IScriptFileService scripts, IEditorDocumentFactory documents, IPathPickerService paths) : ViewModelBase
{
    // What the application opens; anything else could be a program.
    private static readonly string[] Openable = [".sql", ".txt", ".md", ".json"];

    private ProjectDetailsDto? _details;
    private int _load;

    /// <summary>The tree of connections, used to open sessions; set by the shell.</summary>
    internal ConnectionTreeViewModel Explorer { get; set; } = null!;

    /// <summary>Shows a page in the central area; set by the shell.</summary>
    internal Action<PageViewModel> ShowPage { get; set; } = _ => { };

    /// <summary>The open text pages; set by the shell.</summary>
    internal Func<IEnumerable<TextFileViewModel>> TextPages { get; set; } = () => [];

    /// <summary>Closes a page of the central area; set by the shell.</summary>
    internal Action<PageViewModel> ClosePage { get; set; } = _ => { };

    /// <summary>Whether the panel shows the project instead of the connections.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TabIndex))]
    private bool _isShown;

    /// <summary>The tab of the left panel: 0 for the connections, 1 for the project.</summary>
    public int TabIndex
    {
        get => IsShown ? 1 : 0;
        set => IsShown = value == 1;
    }

    partial void OnIsShownChanged(bool value) =>
        _ = useCases.RunAsync<IProjectUseCases, Result<Unit>>(u => u.SetPanelShownAsync(value, CancellationToken.None));

    /// <summary>The projects of this machine.</summary>
    public ObservableCollection<ProjectDto> Projects { get; } = [];

    /// <summary>The open project.</summary>
    [ObservableProperty]
    private ProjectDto? _selectedProject;

    /// <summary>Whether a project is open.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CloseProjectCommand), nameof(ForgetProjectCommand))]
    private bool _hasProject;

    /// <summary>The root nodes of the tree.</summary>
    public ObservableCollection<ProjectNodeViewModel> Nodes { get; } = [];

    /// <summary>The selected node.</summary>
    [ObservableProperty]
    private ProjectNodeViewModel? _selectedNode;

    /// <summary>The question being asked, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPrompt))]
    private ProjectPrompt? _prompt;

    /// <summary>Whether something is being asked.</summary>
    public bool HasPrompt => Prompt is not null;

    /// <summary>A warning about the project itself, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWarning))]
    private string _warning = string.Empty;

    /// <summary>Whether there is a warning.</summary>
    public bool HasWarning => Warning.Length > 0;

    /// <summary>Lists the projects and reopens the last one; called once at startup.</summary>
    public async Task InitializeAsync()
    {
        await ReadProjectsAsync();
        var shown = await useCases.RunAsync<IProjectUseCases, Result<bool>>(u => u.GetPanelShownAsync(CancellationToken.None));
        // Only opens: the panel may have been asked for while the preference was being read, and must not close again.
        if (shown is { IsSuccess: true, Value: true })
        {
            IsShown = true;
        }
        var active = await useCases.RunAsync<IProjectUseCases, Result<Guid?>>(u => u.GetActiveAsync(CancellationToken.None));
        if (active.IsSuccess && Projects.FirstOrDefault(p => p.Id == active.Value) is { } project)
        {
            SelectedProject = project;
        }
        else
        {
            await RefreshAsync();
        }
    }

    private async Task ReadProjectsAsync()
    {
        var list = await useCases.RunAsync<IProjectUseCases, Result<IReadOnlyList<ProjectDto>>>(u => u.ListAsync(CancellationToken.None));
        if (Failed(list))
        {
            return;
        }

        // Items are kept when unchanged, so the combo box keeps its selection.
        foreach (var gone in Projects.Where(p => list.Value.All(x => x.Id != p.Id)).ToList())
        {
            Projects.Remove(gone);
        }

        foreach (var project in list.Value.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            if (Projects.All(p => p.Id != project.Id))
            {
                Projects.Add(project);
            }
        }
    }

    partial void OnSelectedProjectChanged(ProjectDto? value)
    {
        Prompt = null;
        _ = ShowProjectAsync(value);
    }

    private async Task ShowProjectAsync(ProjectDto? project)
    {
        Nodes.Clear();
        _details = null;
        Warning = string.Empty;
        HasProject = project is not null;
        await useCases.RunAsync<IProjectUseCases, Result<Unit>>(u => u.SetActiveAsync(project?.Id, CancellationToken.None));
        await RefreshAsync();
    }

    /// <summary>Shows the changes of a file in the Git page; set by the shell.</summary>
    internal Func<string, Task> ShowChanges { get; set; } = _ => Task.CompletedTask;

    /// <summary>Shows the history of a file in the Git page; set by the shell.</summary>
    internal Func<string, Task> ShowHistory { get; set; } = _ => Task.CompletedTask;

    [RelayCommand]
    private Task FileChangesAsync(ProjectNodeViewModel? node) =>
        (node ?? SelectedNode) is { IsFile: true } file ? ShowChanges(file.Path) : Task.CompletedTask;

    [RelayCommand]
    private Task FileHistoryAsync(ProjectNodeViewModel? node) =>
        (node ?? SelectedNode) is { IsFile: true } file ? ShowHistory(file.Path) : Task.CompletedTask;

    /// <summary>Reads the project again: on opening, when the window gets the focus back and after each action.</summary>
    [RelayCommand]
    public async Task RefreshAsync()
    {
        var load = ++_load;
        if (SelectedProject is not { } project)
        {
            _details = null;
            await ReadMarksAsync(null);
            if (load == _load && SelectedProject is null)
            {
                Build(new ProjectTree([], false));
            }

            return;
        }

        var details = await useCases.RunAsync<IProjectUseCases, Result<ProjectDetailsDto>>(u => u.LoadAsync(project.Id, CancellationToken.None));
        if (load != _load || project.Id != SelectedProject?.Id)
        {
            return;
        }

        if (Failed(details))
        {
            Nodes.Clear();
            Warning = ErrorTexts.Describe(details.Error!.Code, details.Error.Message);
            return;
        }

        var tree = await useCases.RunAsync<IProjectFileUseCases, Result<ProjectTree>>(u => u.ListAsync(project.Id, CancellationToken.None));
        if (load != _load || project.Id != SelectedProject?.Id || Failed(tree))
        {
            return;
        }

        await ReadMarksAsync(project.Id);
        if (load != _load || project.Id != SelectedProject?.Id)
        {
            return;
        }

        _details = details.Value;
        Warning = details.Value.ManifestError is not null ? Strings.ProjectManifestBroken
            : details.Value.ReadOnly ? Strings.ProjectManifestNewer
            : tree.Value.Truncated ? Strings.ProjectTruncated
            : string.Empty;
        Build(tree.Value);
        TrackOpenDocuments();
    }

    private void Build(ProjectTree tree)
    {
        var expanded = Flatten(Nodes).Where(n => n.IsExpanded).Select(Key).ToHashSet();
        var selected = SelectedNode is { } s ? Key(s) : null;
        var first = Nodes.Count == 0;
        var folders = new Dictionary<string, ObservableCollection<ProjectNodeViewModel>>(StringComparer.Ordinal);
        var roots = new ObservableCollection<ProjectNodeViewModel>();
        var ties = (_details?.Manifest.Scripts ?? []).ToDictionary(x => x.Path, x => x.Connection, StringComparer.OrdinalIgnoreCase);

        foreach (var entry in tree.Entries.OrderByDescending(e => e.IsFolder).ThenBy(e => e.Path, StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(e => e.Path.Count(c => c == '/')))
        {
            var slash = entry.Path.LastIndexOf('/');
            var parent = slash < 0 ? roots : folders.GetValueOrDefault(entry.Path[..slash]);
            if (parent is null)
            {
                continue;
            }

            var kind = entry.IsLink ? ProjectNodeKind.Link : entry.IsFolder ? ProjectNodeKind.Folder : ProjectNodeKind.File;
            var node = new ProjectNodeViewModel(kind, entry.Path[(slash + 1)..], entry.Path)
            {
                Detail = entry.IsLink ? Strings.ProjectLinkItem : ties.GetValueOrDefault(entry.Path) ?? string.Empty,
            };
            parent.Add(node);
            if (kind == ProjectNodeKind.Folder)
            {
                folders[entry.Path] = node.Children;
            }
        }

        var connections = new ProjectNodeViewModel(ProjectNodeKind.Connections, Strings.ProjectConnections);
        foreach (var connection in _details?.Manifest.Connections ?? [])
        {
            var profile = _details!.Links.TryGetValue(connection.Alias, out var id)
                ? Explorer.Profiles.FirstOrDefault(p => p.Id == id.Value)
                : null;
            connections.Children.Add(new ProjectNodeViewModel(ProjectNodeKind.Connection, connection.Alias, connection.Alias)
            {
                Detail = "→ " + (profile?.Name ?? Strings.ProjectNotLinked),
                Data = connection,
            });
        }

        if (_details is not null)
        {
            roots.Add(connections);
        }

        AddSections(roots);

        Nodes.Clear();
        foreach (var node in roots)
        {
            Nodes.Add(node);
        }

        foreach (var node in Flatten(Nodes))
        {
            node.IsExpanded = first ? node.Path == "Scripts" || node.IsSection : expanded.Contains(Key(node));
        }

        SelectedNode = Flatten(Nodes).FirstOrDefault(n => Key(n) == selected);
    }

    private static string Key(ProjectNodeViewModel node) => $"{node.Kind}|{node.Path}|{node.Name}";

    private static IEnumerable<ProjectNodeViewModel> Flatten(IEnumerable<ProjectNodeViewModel> nodes) =>
        nodes.SelectMany(n => Flatten(n.Children).Prepend(n));

    // ---- Projects ----

    /// <summary>Asks for the name and folder of a new project.</summary>
    [RelayCommand]
    private void NewProject()
    {
        IsShown = true;
        Prompt = new ProjectPrompt(Strings.ProjectFilesCreated)
        {
            HasText = true,
            HasFolder = true,
            Folder = string.Empty,
            Accept = async prompt =>
            {
                var name = prompt.Text.Trim();
                var folder = prompt.Folder.Trim();
                var created = await useCases.RunAsync<IProjectUseCases, Result<ProjectDto>>(u =>
                    u.CreateAsync(name, folder.Length > 0 ? folder : System.IO.Path.Combine(u.DefaultFolder, name), CancellationToken.None));
                await ShowAsync(created);
            },
        };
    }

    /// <summary>Asks for a folder and opens it as a project.</summary>
    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        IsShown = true;
        if (await paths.PickFolderAsync(CancellationToken.None) is { } folder)
        {
            await OpenFolderAsync(folder);
        }
    }

    /// <summary>Opens a folder, asking before writing a project file in it.</summary>
    internal async Task OpenFolderAsync(string folder)
    {
        var opened = await useCases.RunAsync<IProjectUseCases, Result<ProjectDto>>(u => u.OpenFolderAsync(folder, false, CancellationToken.None));
        if (opened.IsFailure && opened.Error!.Code == "project.manifest_missing")
        {
            Prompt = new ProjectPrompt(Strings.ProjectCreateFile)
            {
                Accept = async _ => await ShowAsync(
                    await useCases.RunAsync<IProjectUseCases, Result<ProjectDto>>(u => u.OpenFolderAsync(folder, true, CancellationToken.None))),
            };
            return;
        }

        await ShowAsync(opened);
    }

    /// <summary>Adds a project just created, opened or cloned to the list and opens it.</summary>
    internal async Task ShowAsync(Result<ProjectDto> project)
    {
        if (Failed(project))
        {
            return;
        }

        Prompt = null;
        await ReadProjectsAsync();
        var item = Projects.FirstOrDefault(p => p.Id == project.Value.Id);
        if (SelectedProject == item)
        {
            await RefreshAsync();
        }
        else
        {
            SelectedProject = item;
        }
    }

    /// <summary>Chooses the folder of a new project: the project goes in a folder of its own inside it.</summary>
    [RelayCommand]
    private async Task BrowseFolderAsync()
    {
        if (Prompt is { } prompt && await paths.PickFolderAsync(CancellationToken.None) is { } folder)
        {
            prompt.Folder = folder;
        }
    }

    [RelayCommand(CanExecute = nameof(HasProject))]
    private void CloseProject() => SelectedProject = null;

    [RelayCommand(CanExecute = nameof(HasProject))]
    private async Task ForgetProjectAsync()
    {
        if (SelectedProject is { } project
            && !Failed(await useCases.RunAsync<IProjectUseCases, Result<Unit>>(u => u.ForgetAsync(project.Id, CancellationToken.None))))
        {
            SelectedProject = null;
            Projects.Remove(project);
        }
    }

    // ---- Prompts ----

    [RelayCommand]
    private async Task AcceptPromptAsync()
    {
        if (Prompt is { } prompt)
        {
            // Removing the question clears its controls, which write empty values back.
            var (text, folder, choice) = (prompt.Text, prompt.Folder, prompt.Choice);
            Prompt = null;
            (prompt.Text, prompt.Folder, prompt.Choice) = (text, folder, choice);
            await prompt.Accept(prompt);
        }
    }

    [RelayCommand]
    private void DismissPrompt() => Prompt = null;

    // ---- Files ----

    private string FolderOf(ProjectNodeViewModel? node) => node switch
    {
        { IsFolder: true } => node.Path + "/",
        { IsFile: true } when node.Path.LastIndexOf('/') is var slash and >= 0 => node.Path[..(slash + 1)],
        { IsFile: true } => string.Empty,
        _ => "Scripts/",
    };

    [RelayCommand]
    private void NewScript(ProjectNodeViewModel? node) => AskNewItem(node ?? SelectedNode, Strings.ProjectScriptName, folder: false);

    [RelayCommand]
    private void NewFolder(ProjectNodeViewModel? node) => AskNewItem(node ?? SelectedNode, Strings.ProjectFolderName, folder: true);

    private void AskNewItem(ProjectNodeViewModel? node, string question, bool folder)
    {
        if (SelectedProject is not { } project)
        {
            return;
        }

        var parent = FolderOf(node);
        Prompt = new ProjectPrompt(Strings.Format(question, parent.Length > 0 ? parent : Strings.ProjectRootItem))
        {
            HasText = true,
            Accept = async prompt =>
            {
                var name = prompt.Text.Trim();
                if (!folder && System.IO.Path.GetExtension(name).Length == 0)
                {
                    name += ".sql";
                }

                var path = parent + name;
                var created = await useCases.RunAsync<IProjectFileUseCases, Result<Unit>>(u => folder
                    ? u.CreateFolderAsync(project.Id, path, CancellationToken.None)
                    : u.CreateFileAsync(project.Id, path, CancellationToken.None));
                if (!Failed(created))
                {
                    await RefreshAsync();
                    if (!folder && Flatten(Nodes).FirstOrDefault(n => n.Path == path) is { } added)
                    {
                        await OpenAsync(added);
                    }
                }
            },
        };
    }

    [RelayCommand]
    private void Rename(ProjectNodeViewModel? node)
    {
        if ((node ?? SelectedNode) is not { CanRename: true } item)
        {
            return;
        }

        if (item.IsShortcut)
        {
            RenameShortcut(item);
            return;
        }

        if (SelectedProject is not { } project)
        {
            return;
        }

        Prompt = new ProjectPrompt(item.IsConnection ? Strings.ProjectAliasName : Strings.Format(Strings.ProjectNewName, item.Name))
        {
            HasText = true,
            Text = item.Name,
            Accept = async prompt =>
            {
                var name = prompt.Text.Trim();
                var parent = item.Path[..(item.Path.LastIndexOf('/') + 1)];
                var renamed = item.IsConnection
                    ? await useCases.RunAsync<IProjectUseCases, Result<Unit>>(u =>
                        u.RenameAliasAsync(project.Id, item.Path, name, CancellationToken.None))
                    : await useCases.RunAsync<IProjectFileUseCases, Result<Unit>>(u =>
                        u.RenameAsync(project.Id, item.Path, parent + name, CancellationToken.None));
                if (!Failed(renamed))
                {
                    await RefreshAsync();
                }
            },
        };
    }

    [RelayCommand]
    private async Task DuplicateAsync(ProjectNodeViewModel? node)
    {
        if ((node ?? SelectedNode) is { IsFile: true } item && SelectedProject is { } project
            && !Failed(await useCases.RunAsync<IProjectFileUseCases, Result<string>>(u =>
                u.DuplicateAsync(project.Id, item.Path, CancellationToken.None))))
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    private void Delete(ProjectNodeViewModel? node)
    {
        if ((node ?? SelectedNode) is not { CanDelete: true } item)
        {
            return;
        }

        if (item.IsShortcut)
        {
            _ = RemoveShortcutAsync(item);
            return;
        }

        if (SelectedProject is not { } project)
        {
            return;
        }

        var question = item.IsConnection ? Strings.ProjectRemoveConnection : Strings.ProjectDeleteFile;
        Prompt = new ProjectPrompt(Strings.Format(question, item.Name))
        {
            Accept = async _ =>
            {
                var removed = item.IsConnection
                    ? await useCases.RunAsync<IProjectUseCases, Result<Unit>>(u =>
                        u.RemoveConnectionAsync(project.Id, item.Path, CancellationToken.None))
                    : await useCases.RunAsync<IProjectFileUseCases, Result<Unit>>(u =>
                        u.DeleteAsync(project.Id, item.Path, CancellationToken.None));
                if (!Failed(removed))
                {
                    await RefreshAsync();
                }
            },
        };
    }

    // ---- Opening ----

    /// <summary>
    /// Opens a node. A script tied to a connection opens in the session of that connection; without one it opens as text. Opening
    /// never executes anything.
    /// </summary>
    [RelayCommand]
    public async Task OpenAsync(ProjectNodeViewModel? node)
    {
        if ((node ?? SelectedNode) is not { CanOpen: true } item)
        {
            return;
        }

        if (item.IsShortcut)
        {
            await OpenShortcutAsync(item);
            return;
        }

        if (SelectedProject is not { } project || _details is null)
        {
            return;
        }

        if (item.IsConnection)
        {
            if (_details.Links.TryGetValue(item.Path, out var linked) && Explorer.NodeOf(linked.Value) is { } connection)
            {
                await Explorer.EnsureSessionAsync(connection);
            }
            else
            {
                SetConnection(item);
            }

            return;
        }

        await OpenFileAsync(project.Id, item.Path);
    }

    /// <summary>Opens a file of the project and returns the text page or the session tab that shows it.</summary>
    internal async Task<object?> OpenFileAsync(Guid projectId, string path)
    {
        if (!Openable.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
        {
            UserNotices.Post(true, Strings.ProjectNotOpenable);
            return null;
        }

        var resolved = await useCases.RunAsync<IProjectFileUseCases, Result<string>>(u => u.ResolveAsync(projectId, path, CancellationToken.None));
        if (Failed(resolved))
        {
            return null;
        }

        var full = resolved.Value;
        var alias = _details?.Manifest.Scripts.FirstOrDefault(s => string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase))?.Connection;
        if (alias is not null && _details!.Links.TryGetValue(alias, out var id) && Explorer.NodeOf(id.Value) is { } node
            && TextPages().All(p => !SamePath(p.FilePath, full)))
        {
            if (await Explorer.EnsureSessionAsync(node) is not { } workspace)
            {
                return null;
            }

            await workspace.OpenPathAsync(full);
            ShowPage(workspace);
            TrackOpenDocuments();
            return workspace.Tabs.FirstOrDefault(t => t.FilePath is { } p && SamePath(p, full));
        }

        if (TextPages().FirstOrDefault(p => SamePath(p.FilePath, full)) is { } open)
        {
            ShowPage(open);
            return open;
        }

        var content = await scripts.ReadAsync(full, CancellationToken.None);
        if (content.IsFailure)
        {
            UserNotices.Post(true, Strings.Format(Strings.ScriptOpenFailed, Messages.Translate(content.Error!.Message)));
            return null;
        }

        var page = new TextFileViewModel(scripts, documents.Create(), content.Value)
        {
            Close = ClosePage,
        };
        page.Connect = p => ChooseAndOpenAsync(projectId, path, p);
        ShowPage(page);
        TrackOpenDocuments();
        return page;
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(left, right, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    // ---- Connections ----

    [RelayCommand]
    private void AddConnection()
    {
        if (SelectedProject is not { } project)
        {
            return;
        }

        var choices = Choices(Explorer.Profiles);
        if (choices.Length == 0)
        {
            return;
        }

        Prompt = new ProjectPrompt(Strings.ProjectAddConnection)
        {
            Choices = choices,
            Choice = choices[0],
            Accept = async prompt =>
            {
                if (prompt.Choice?.Value is Guid id
                    && !Failed(await useCases.RunAsync<IProjectUseCases, Result<string>>(u =>
                        u.AddConnectionAsync(project.Id, new ConnectionId(id), CancellationToken.None))))
                {
                    await RefreshAsync();
                }
            },
        };
    }

    private static PromptChoice[] Choices(IEnumerable<ConnectionItemViewModel> profiles) =>
        [.. profiles.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Select(p => new PromptChoice(p.Name, p.Id))];

    /// <summary>Chooses the local connection of an alias, or the connection of a script.</summary>
    [RelayCommand]
    private void SetConnection(ProjectNodeViewModel? node)
    {
        if ((node ?? SelectedNode) is not { } item || SelectedProject is not { } project || _details is null)
        {
            return;
        }

        if (item.Data is ProjectConnectionAlias declared)
        {
            var same = Choices(Explorer.Profiles.Where(p => p.Profile.ConnectorId == declared.ConnectorId));
            if (same.Length == 0)
            {
                UserNotices.Post(true, Strings.ProjectMismatch);
                return;
            }

            Prompt = new ProjectPrompt(Strings.Format(Strings.ProjectChooseConnection, declared.Alias))
            {
                Choices = same,
                Choice = same[0],
                Accept = async prompt =>
                {
                    if (prompt.Choice?.Value is Guid id
                        && !Failed(await useCases.RunAsync<IProjectUseCases, Result<Unit>>(u =>
                            u.LinkAsync(project.Id, declared.Alias, new ConnectionId(id), CancellationToken.None))))
                    {
                        await RefreshAsync();
                    }
                },
            };
        }
        else if (item.IsFile)
        {
            AskScriptConnection(project.Id, item.Path, _ => Task.CompletedTask);
        }
    }

    // The aliases of the project, then every saved connection, which becomes an alias when chosen.
    private void AskScriptConnection(Guid projectId, string path, Func<bool, Task> then)
    {
        var choices = _details!.Manifest.Connections.Select(c => new PromptChoice(c.Alias, c.Alias))
            .Concat(Choices(Explorer.Profiles))
            .Prepend(new PromptChoice(Strings.ProjectNoConnection, null))
            .ToArray();
        var current = _details.Manifest.Scripts.FirstOrDefault(s => string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase))?.Connection;
        Prompt = new ProjectPrompt(Strings.Format(Strings.ProjectChooseConnection, path))
        {
            Choices = choices,
            Choice = choices.FirstOrDefault(c => Equals(c.Value, current)) ?? choices[0],
            Accept = async prompt =>
            {
                var alias = prompt.Choice?.Value as string;
                if (prompt.Choice?.Value is Guid id)
                {
                    var existing = _details.Links.FirstOrDefault(l => l.Value.Value == id).Key;
                    if (existing is null)
                    {
                        var added = await useCases.RunAsync<IProjectUseCases, Result<string>>(u =>
                            u.AddConnectionAsync(projectId, new ConnectionId(id), CancellationToken.None));
                        if (Failed(added))
                        {
                            return;
                        }

                        existing = added.Value;
                    }

                    alias = existing;
                }

                if (!Failed(await useCases.RunAsync<IProjectUseCases, Result<Unit>>(u =>
                    u.SetScriptConnectionAsync(projectId, path, alias, CancellationToken.None))))
                {
                    await RefreshAsync();
                    await then(alias is not null);
                }
            },
        };
    }

    // From the text page: once a connection is set, the script reopens in its session.
    private Task ChooseAndOpenAsync(Guid projectId, string path, TextFileViewModel page)
    {
        if (page.IsDirty)
        {
            return page.SaveCommand.ExecuteAsync(null).ContinueWith(
                _ => page.IsDirty ? Task.CompletedTask : ChooseAndOpenAsync(projectId, path, page),
                TaskScheduler.FromCurrentSynchronizationContext()).Unwrap();
        }

        if (SelectedProject?.Id == projectId && _details is not null)
        {
            IsShown = true;
            AskScriptConnection(projectId, path, async linked =>
            {
                if (linked)
                {
                    ClosePage(page);
                    await OpenFileAsync(projectId, path);
                }
            });
        }

        return Task.CompletedTask;
    }

    private static bool Failed<T>(Result<T> result)
    {
        if (result.IsSuccess)
        {
            return false;
        }

        if (!result.IsCancelled)
        {
            UserNotices.Post(true, ErrorTexts.Describe(result.Error!.Code, result.Error.Message));
        }

        return true;
    }
}
