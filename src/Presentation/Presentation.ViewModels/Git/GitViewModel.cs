using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Git;

/// <summary>A changed file in one of the two lists.</summary>
public sealed record GitChangeItem(GitFileChange Change, bool Staged)
{
    /// <summary>The letter and the path.</summary>
    public string Text => (Change.Conflict ? "!" : Staged ? Change.Index.ToString() : Change.Work.ToString())
        + "  " + (Change.OldPath is { } old ? old + " → " : string.Empty) + Change.Path;
}

/// <summary>A line of a difference.</summary>
public sealed record DiffLine(string Text, bool Added, bool Removed, bool Header);

/// <summary>A question before an action of Git.</summary>
public sealed record GitQuestion(IReadOnlyList<string> Lines, string ConfirmText, Func<Task> Accept)
{
    /// <summary>What to do when the user gives up.</summary>
    public Func<Task>? Decline { get; init; }
}

/// <summary>The Git page of the open project (RF-MDA-060 to 066).</summary>
public sealed partial class GitViewModel(IUseCaseRunner useCases, IPathPickerService paths) : PageViewModel
{
    private CancellationTokenSource? _running;
    private string? _historyPath;
    private int _load;
    private int _diffLoad;
    private Guid? _questionProject;

    // The project whose files are on the screen: another one may have been opened since they were read.
    private Guid? _shown;

    /// <inheritdoc />
    public override string Title => "Git";

    /// <summary>The open project; set by the shell.</summary>
    internal Func<ProjectDto?> Project { get; set; } = () => null;

    /// <summary>How many files of the project have changes not saved; set by the shell.</summary>
    internal Func<ProjectDto, int> Unsaved { get; set; } = _ => 0;

    /// <summary>Reads again the open files and the tree, after Git changed the folder; set by the shell.</summary>
    internal Func<Task> Reload { get; set; } = () => Task.CompletedTask;

    /// <summary>Opens a cloned project; set by the shell.</summary>
    internal Func<ProjectDto, Task> Opened { get; set; } = _ => Task.CompletedTask;

    /// <summary>Changes on the stage.</summary>
    public ObservableCollection<GitChangeItem> Staged { get; } = [];

    /// <summary>Changes outside the stage.</summary>
    public ObservableCollection<GitChangeItem> Pending { get; } = [];

    /// <summary>The history.</summary>
    public ObservableCollection<GitCommitDto> Commits { get; } = [];

    /// <summary>Files of the selected commit.</summary>
    public ObservableCollection<GitCommitFileDto> CommitFiles { get; } = [];

    /// <summary>Branches.</summary>
    public ObservableCollection<GitBranchDto> Branches { get; } = [];

    /// <summary>Lines of the difference shown.</summary>
    public ObservableCollection<DiffLine> Diff { get; } = [];

    /// <summary>Whether a repository is ready to work with.</summary>
    [ObservableProperty]
    private bool _isReady;

    /// <summary>Why Git is not working, or a warning.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string _message = string.Empty;

    /// <summary>Whether there is a message.</summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>Whether the folder can get a repository.</summary>
    [ObservableProperty]
    private bool _canInit;

    /// <summary>The blocked configuration can be trusted.</summary>
    [ObservableProperty]
    private bool _canTrust;

    private string? _trustHash;

    /// <summary>Branch, commits to send and to receive.</summary>
    [ObservableProperty]
    private string _header = string.Empty;

    /// <summary>A merge waits.</summary>
    [ObservableProperty]
    private bool _isMerging;

    /// <summary>Whether Git is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isBusy;

    /// <summary>Whether actions are accepted.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>What Git is saying while it works, or the outcome.</summary>
    [ObservableProperty]
    private string _status = string.Empty;

    /// <summary>Whether the outcome is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>The question waiting for an answer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasQuestion))]
    private GitQuestion? _question;

    /// <summary>Whether there is a question.</summary>
    public bool HasQuestion => Question is not null;

    /// <summary>Message of the next commit.</summary>
    [ObservableProperty]
    private string _commitMessage = string.Empty;

    /// <summary>Name of a new branch.</summary>
    [ObservableProperty]
    private string _newBranch = string.Empty;

    /// <summary>Address of the remote to add.</summary>
    [ObservableProperty]
    private string _remoteAddress = string.Empty;

    /// <summary>Whether the repository has no remote.</summary>
    [ObservableProperty]
    private bool _needsRemote;

    /// <summary>Selected change on the stage.</summary>
    [ObservableProperty]
    private GitChangeItem? _selectedStaged;

    /// <summary>Selected change outside the stage.</summary>
    [ObservableProperty]
    private GitChangeItem? _selectedPending;

    /// <summary>Selected commit.</summary>
    [ObservableProperty]
    private GitCommitDto? _selectedCommit;

    /// <summary>Selected file of the commit.</summary>
    [ObservableProperty]
    private GitCommitFileDto? _selectedCommitFile;

    /// <summary>Selected branch.</summary>
    [ObservableProperty]
    private GitBranchDto? _selectedBranch;

    /// <summary>Selected tab: changes, history, branches.</summary>
    [ObservableProperty]
    private int _tabIndex;

    /// <summary>Whether Git was not found, so the folder can be chosen.</summary>
    [ObservableProperty]
    private bool _needsGitFolder;

    /// <summary>Folder of the Git program.</summary>
    [ObservableProperty]
    private string _gitFolder = string.Empty;

    [RelayCommand]
    private async Task SaveGitFolderAsync()
    {
        var folder = GitFolder;
        var saved = await useCases.RunAsync<IGitRepositoryUseCases, Result<Unit>>(u => u.SetFolderAsync(folder, CancellationToken.None));
        if (saved.IsFailure)
        {
            Report(saved.Error!);
            return;
        }

        await RefreshAsync();
    }

    [RelayCommand]
    private async Task BrowseGitFolderAsync()
    {
        if (await paths.PickFolderAsync(CancellationToken.None) is { } folder)
        {
            GitFolder = folder;
            await SaveGitFolderAsync();
        }
    }

    /// <summary>Whether the clone form is shown.</summary>
    [ObservableProperty]
    private bool _isCloning;

    /// <summary>Address to clone.</summary>
    [ObservableProperty]
    private string _cloneAddress = string.Empty;

    /// <summary>Folder to clone into.</summary>
    [ObservableProperty]
    private string _cloneFolder = string.Empty;

    /// <inheritdoc />
    public override Task OnNavigatedToAsync() => RefreshAsync();

    partial void OnSelectedStagedChanged(GitChangeItem? value)
    {
        if (value is not null)
        {
            SelectedPending = null;
            _ = ShowDiffAsync(new GitDiffRequest(value.Change.Path, true));
        }
    }

    partial void OnSelectedPendingChanged(GitChangeItem? value)
    {
        if (value is not null)
        {
            SelectedStaged = null;
            _ = ShowDiffAsync(new GitDiffRequest(value.Change.Path, false));
        }
    }

    partial void OnSelectedCommitChanged(GitCommitDto? value) => _ = ShowCommitAsync(value);

    partial void OnSelectedCommitFileChanged(GitCommitFileDto? value)
    {
        if (value is not null && SelectedCommit is { } commit)
        {
            _ = ShowDiffAsync(new GitDiffRequest(value.Path, false, commit.Hash));
        }
    }

    partial void OnTabIndexChanged(int value)
    {
        Diff.Clear();
        if (value == 1)
        {
            _ = LoadHistoryAsync(more: false);
        }
        else if (value == 2)
        {
            _ = LoadBranchesAsync();
        }
    }

    /// <summary>Reads the repository again.</summary>
    [RelayCommand]
    public async Task RefreshAsync()
    {
        var load = ++_load;
        if (Project() is not { } project)
        {
            _shown = null;
            Clear(Strings.GitNoProject);
            return;
        }

        var overview = await useCases.RunAsync<IGitRepositoryUseCases, Result<GitOverviewDto>>(u => u.GetAsync(project.Id, CancellationToken.None));
        if (load != _load || project.Id != Project()?.Id)
        {
            return;
        }

        if (_shown != project.Id)
        {
            _shown = project.Id;
            _historyPath = null;
            Commits.Clear();
            CommitFiles.Clear();
            Branches.Clear();
            Diff.Clear();
            DropQuestion();
        }

        if (overview.IsFailure)
        {
            Clear(ErrorTexts.Describe(overview.Error!.Code, overview.Error.Message));
            return;
        }

        var repository = overview.Value.Repository;
        _trustHash = repository.ConfigurationHash;
        NeedsGitFolder = repository.State is GitState.NotInstalled or GitState.UnsupportedVersion;
        if (NeedsGitFolder)
        {
            var folder = await useCases.RunAsync<IGitRepositoryUseCases, Result<string>>(u => u.GetFolderAsync(CancellationToken.None));
            GitFolder = folder.IsSuccess ? folder.Value : string.Empty;
        }

        CanInit = repository.State == GitState.NotARepository;
        CanTrust = repository.State == GitState.BlockedConfiguration && repository.ConfigurationHash is not null;
        IsReady = repository.State == GitState.Ready;
        Message = repository.State switch
        {
            GitState.NotInstalled => Strings.GitNotInstalled,
            GitState.UnsupportedVersion => Strings.GitOldVersion,
            GitState.NotARepository => Strings.GitNotRepository,
            GitState.OwnedByOther => Strings.GitOwnedByOther,
            GitState.BlockedConfiguration => Strings.Format(Strings.GitBlocked, string.Join(Environment.NewLine, repository.BlockedEntries)),
            _ => repository.HasHooks ? Strings.GitHasHooks : string.Empty,
        };

        var selectedStaged = SelectedStaged?.Change.Path;
        var selectedPending = SelectedPending?.Change.Path;
        Staged.Clear();
        Pending.Clear();
        if (overview.Value.Status is not { } status)
        {
            Header = string.Empty;
            IsMerging = false;
            NeedsRemote = false;
            Diff.Clear();
            return;
        }

        foreach (var change in status.Changes)
        {
            if (!change.Conflict && !change.Untracked && change.Index != ' ')
            {
                Staged.Add(new GitChangeItem(change, true));
            }

            if (change.Conflict || change.Work != ' ')
            {
                Pending.Add(new GitChangeItem(change, false));
            }
        }

        // Without an upstream Git counts nothing: "0 to send" would say the opposite of the truth.
        Header = status is { Upstream: null, HasCommits: true, Remotes.Count: > 0 }
            ? Strings.Format(Strings.GitHeaderNeverSent, status.Branch, status.Remotes[0].Name)
            : Strings.Format(
                Strings.GitHeader, status.Branch, status.Upstream ?? status.Remotes.FirstOrDefault()?.Name ?? "—", status.Ahead, status.Behind);
        IsMerging = status.Operation == GitOperation.Merge;
        NeedsRemote = status.Remotes.Count == 0;
        if (status.Operation is not (GitOperation.None or GitOperation.Merge))
        {
            Message = Strings.Format(Strings.GitOutsideOperation, status.Operation);
        }

        SelectedStaged = Staged.FirstOrDefault(s => s.Change.Path == selectedStaged);
        SelectedPending = Pending.FirstOrDefault(s => s.Change.Path == selectedPending);
        if (SelectedStaged is null && SelectedPending is null && TabIndex == 0)
        {
            Diff.Clear();
        }
    }

    private void Clear(string message)
    {
        Message = message;
        IsReady = CanInit = CanTrust = IsMerging = NeedsRemote = false;
        Header = string.Empty;
        Staged.Clear();
        Pending.Clear();
        Commits.Clear();
        CommitFiles.Clear();
        Branches.Clear();
        Diff.Clear();
        DropQuestion();
    }

    // The question of a clone stays: only its answer says what to do with the folder already downloaded.
    private void DropQuestion()
    {
        if (Question?.Decline is null)
        {
            Question = null;
        }
    }

    /// <summary>Another project was opened: a page already used shows it instead of the files of the previous one.</summary>
    internal async Task OnProjectChangedAsync()
    {
        if (_load == 0 || _shown == Project()?.Id)
        {
            return;
        }

        await RefreshAsync();
        if (TabIndex == 1)
        {
            await LoadHistoryAsync(more: false);
        }
        else if (TabIndex == 2)
        {
            await LoadBranchesAsync();
        }
    }

    private async Task ShowDiffAsync(GitDiffRequest request)
    {
        // Only the last file chosen is shown, whatever the order the answers come in.
        var load = ++_diffLoad;
        if (Project() is not { } project)
        {
            return;
        }

        var diff = await useCases.RunAsync<IGitRepositoryUseCases, Result<GitDiffDto>>(u => u.GetDiffAsync(project.Id, request, CancellationToken.None));
        if (load != _diffLoad || project.Id != Project()?.Id)
        {
            return;
        }

        Diff.Clear();
        if (diff.IsFailure)
        {
            Report(diff.Error!);
            return;
        }

        var header = true;
        foreach (var raw in diff.Value.Text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            header = !line.StartsWith("@@", StringComparison.Ordinal) && (header || line.StartsWith("diff --git", StringComparison.Ordinal));
            Diff.Add(new DiffLine(line, !header && line.StartsWith('+'), !header && line.StartsWith('-'), header || line.StartsWith("@@", StringComparison.Ordinal)));
        }

        if (diff.Value.Truncated)
        {
            Diff.Add(new DiffLine(Strings.GitDiffTruncated, false, false, true));
        }
    }

    private async Task ShowCommitAsync(GitCommitDto? commit)
    {
        CommitFiles.Clear();
        Diff.Clear();
        if (commit is null || Project() is not { } project)
        {
            return;
        }

        var files = await useCases.RunAsync<IGitRepositoryUseCases, Result<IReadOnlyList<GitCommitFileDto>>>(u =>
            u.GetCommitFilesAsync(project.Id, commit.Hash, CancellationToken.None));
        if (files.IsSuccess && SelectedCommit == commit)
        {
            foreach (var file in files.Value)
            {
                CommitFiles.Add(file);
            }
        }
    }

    private async Task LoadHistoryAsync(bool more)
    {
        if (Project() is not { } project || !IsReady)
        {
            return;
        }

        var skip = more ? Commits.Count : 0;
        var path = _historyPath;
        var log = await useCases.RunAsync<IGitRepositoryUseCases, Result<IReadOnlyList<GitCommitDto>>>(u =>
            u.LogAsync(project.Id, path, skip, CancellationToken.None));
        if (!more)
        {
            Commits.Clear();
        }

        if (log.IsFailure)
        {
            Report(log.Error!);
            return;
        }

        foreach (var commit in log.Value)
        {
            Commits.Add(commit);
        }
    }

    private async Task LoadBranchesAsync()
    {
        if (Project() is not { } project || !IsReady)
        {
            return;
        }

        var branches = await useCases.RunAsync<IGitBranchUseCases, Result<IReadOnlyList<GitBranchDto>>>(u => u.ListAsync(project.Id, CancellationToken.None));
        Branches.Clear();
        if (branches.IsFailure)
        {
            Report(branches.Error!);
            return;
        }

        foreach (var branch in branches.Value)
        {
            Branches.Add(branch);
        }
    }

    private void Report(Error error)
    {
        StatusIsError = true;
        Status = ErrorTexts.Describe(error.Code, error.Message);
        UserNotices.Post(true, Status);
    }

    private void Succeeded(string message)
    {
        StatusIsError = false;
        Status = message;
        UserNotices.Post(false, message);
    }

    // Runs one operation at a time, with its progress and a way to cancel, and reads the repository again after it.
    private async Task<bool> RunAsync<TUseCase>(
        Func<TUseCase, ProjectDto, Action<string>, CancellationToken, Task<Result<Unit>>> operation, string done, bool touchesFiles = false)
        where TUseCase : notnull
    {
        if (IsBusy || Project() is not { } project)
        {
            return false;
        }

        // What was chosen on the screen belongs to the project shown, never to one opened after it.
        if (_shown != project.Id)
        {
            await RefreshAsync();
            return false;
        }

        if (touchesFiles && RefuseUnsaved(project))
        {
            return false;
        }

        IsBusy = true;
        StatusIsError = false;
        Status = Strings.WorkspaceRunning;
        using var cancellation = new CancellationTokenSource();
        _running = cancellation;
        var progress = (IProgress<string>)new Progress<string>(line => Status = line);
        var token = cancellation.Token;
        Result<Unit> result;
        try
        {
            result = await useCases.RunAsync<TUseCase, Result<Unit>>(u => operation(u, project, progress.Report, token));
        }
        catch (OperationCanceledException)
        {
            result = Result.Failure(new Error("git.cancelled", Strings.WorkspaceCancelled, ErrorCategory.Cancellation));
        }
        finally
        {
            _running = null;
            IsBusy = false;
        }

        if (result.IsSuccess)
        {
            Succeeded(done);
        }
        else
        {
            Report(result.Error!);
        }

        // A failed merge changes files too.
        if (touchesFiles)
        {
            await Reload();
        }

        await RefreshAsync();
        if (TabIndex == 1)
        {
            await LoadHistoryAsync(more: false);
        }
        else if (TabIndex == 2)
        {
            await LoadBranchesAsync();
        }

        return result.IsSuccess;
    }

    private bool RefuseUnsaved(ProjectDto project)
    {
        var unsaved = Unsaved(project);
        if (unsaved == 0)
        {
            return false;
        }

        StatusIsError = true;
        Status = Strings.Format(Strings.GitUnsaved, unsaved);
        UserNotices.Post(true, Status);
        return true;
    }

    [RelayCommand]
    private void Cancel() => _running?.Cancel();

    partial void OnQuestionChanged(GitQuestion? value) => _questionProject = value is null ? null : _shown;

    [RelayCommand]
    private async Task AnswerAsync()
    {
        if (Question is { } question)
        {
            // The action runs on the open project: an answer given after another one was opened must not reach its files. Only the
            // clone, which has something to give up, does not depend on the project.
            var asked = _questionProject;
            Question = null;
            if (question.Decline is null && asked != Project()?.Id)
            {
                await RefreshAsync();
                return;
            }

            await question.Accept();
        }
    }

    [RelayCommand]
    private async Task DeclineAsync()
    {
        if (Question is { } question)
        {
            Question = null;
            if (question.Decline is { } decline)
            {
                await decline();
            }
        }
    }

    [RelayCommand]
    private Task InitAsync() =>
        RunAsync<IGitRepositoryUseCases>((u, p, _, t) => u.InitAsync(p.Id, t), Strings.GitInitialized, touchesFiles: true);

    [RelayCommand]
    private void Trust()
    {
        if (_trustHash is { } hash)
        {
            Question = new GitQuestion(
                [Message, Strings.GitTrustWarning], Strings.GitTrust,
                () => RunAsync<IGitRepositoryUseCases>((u, p, _, t) => u.TrustAsync(p.Id, hash, t), Strings.GitTrusted));
        }
    }

    private Task StageAsync(IReadOnlyList<string> files, bool stage) =>
        files.Count == 0
            ? Task.CompletedTask
            : RunAsync<IGitRepositoryUseCases>((u, p, _, t) => u.StageAsync(p.Id, files, stage, t), stage ? Strings.GitStaged : Strings.GitUnstaged);

    [RelayCommand]
    private Task AddAsync() => StageAsync(SelectedPending is { Change.Conflict: false } item ? [item.Change.Path] : [], true);

    [RelayCommand]
    private Task AddAllAsync() => StageAsync([.. Pending.Where(p => !p.Change.Conflict).Select(p => p.Change.Path)], true);

    [RelayCommand]
    private Task RemoveAsync() => StageAsync(SelectedStaged is { } item ? Paths(item) : [], false);

    [RelayCommand]
    private Task RemoveAllAsync() => StageAsync([.. Staged.SelectMany(Paths)], false);

    private static string[] Paths(GitChangeItem item) =>
        item.Change.OldPath is { } old ? [old, item.Change.Path] : [item.Change.Path];

    [RelayCommand]
    private void Discard()
    {
        if (SelectedPending is { Change.Conflict: false } item)
        {
            string[] files = [item.Change.Path];
            Question = new GitQuestion(
                [Strings.Format(item.Change.Untracked ? Strings.GitDeleteUnknown : Strings.GitDiscardQuestion, item.Change.Path)], Strings.GitDiscard,
                () => RunAsync<IGitRepositoryUseCases>((u, p, _, t) => u.DiscardAsync(p.Id, files, t), Strings.GitDiscarded, touchesFiles: true));
        }
    }

    [RelayCommand]
    private Task CommitAsync() => CommitAsync(push: false);

    [RelayCommand]
    private Task CommitAndPushAsync() => CommitAsync(push: true);

    private async Task CommitAsync(bool push)
    {
        if (IsBusy || Project() is not { } project)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(CommitMessage) || Staged.Count == 0)
        {
            Report(Error.Validation("git.message_required", Strings.GitCommitNeeds));
            return;
        }

        var preview = await useCases.RunAsync<IGitCommitUseCase, Result<GitCommitPreview>>(u => u.PrepareAsync(project.Id, CancellationToken.None));
        if (preview.IsFailure)
        {
            Report(preview.Error!);
            return;
        }

        var message = CommitMessage;
        var token = preview.Value.Token;
        async Task RunCommitAsync()
        {
            if (await RunAsync<IGitCommitUseCase>((u, p, _, t) => u.CommitAsync(p.Id, message, token, t), Strings.GitCommitted))
            {
                CommitMessage = string.Empty;
                if (push)
                {
                    await PushAsync();
                }
            }
        }

        if (preview.Value.Findings.Count == 0)
        {
            await RunCommitAsync();
        }
        else
        {
            Question = new GitQuestion([.. Describe(preview.Value.Findings)], Strings.GitCommitAnyway, RunCommitAsync);
        }
    }

    private static IEnumerable<string> Describe(IReadOnlyList<PublicationFinding> findings)
    {
        foreach (var finding in findings.Take(20))
        {
            var risk = finding.Risk switch
            {
                PublicationRisk.Secret => Strings.GitFindingSecret,
                PublicationRisk.Credential => Strings.GitFindingCredential,
                PublicationRisk.Data => Strings.GitFindingData,
                _ => Strings.GitFindingNotRead,
            };
            var path = finding.Path == GitAddedLine.Message ? Strings.GitFindingMessage : finding.Path;
            yield return finding.Line > 0 ? $"{risk}: {path}:{finding.Line}" : $"{risk}: {path}";
        }

        if (findings.Count > 20)
        {
            yield return Strings.Format(Strings.GitFindingMore, findings.Count - 20);
        }

        yield return Strings.GitFindingNote;
    }

    /// <summary>Downloads from the remote.</summary>
    [RelayCommand]
    public Task FetchAsync() => RunAsync<IGitSyncUseCase>((u, p, progress, t) => u.FetchAsync(p.Id, progress, t), Strings.GitFetched);

    /// <summary>Brings in the changes of the remote.</summary>
    [RelayCommand]
    public Task PullAsync() =>
        RunAsync<IGitSyncUseCase>((u, p, progress, t) => u.PullAsync(p.Id, progress, t), Strings.GitPulled, touchesFiles: true);

    /// <summary>Shows what would be sent and asks.</summary>
    [RelayCommand]
    public async Task PushAsync()
    {
        if (IsBusy || Project() is not { } project)
        {
            return;
        }

        var preview = await useCases.RunAsync<IGitSyncUseCase, Result<GitPushPreview>>(u => u.PreparePushAsync(project.Id, CancellationToken.None));
        if (preview.IsFailure)
        {
            Report(preview.Error!);
            return;
        }

        var (send, token) = (preview.Value, preview.Value.Token);
        List<string> lines = [Strings.Format(Strings.GitPushQuestion, send.Commits, send.Branch, send.Remote, send.Address)];
        if (send.Findings.Count > 0)
        {
            lines.AddRange(Describe(send.Findings));
        }

        Question = new GitQuestion(
            lines, Strings.GitPush,
            () => RunAsync<IGitSyncUseCase>((u, p, progress, t) => u.PushAsync(p.Id, token, progress, t), Strings.GitPushed));
    }

    [RelayCommand]
    private Task SetRemoteAsync()
    {
        var address = RemoteAddress;
        return RunAsync<IGitBranchUseCases>((u, p, _, t) => u.SetRemoteAsync(p.Id, address, t), Strings.GitRemoteAdded);
    }

    [RelayCommand]
    private Task LoadMoreAsync() => LoadHistoryAsync(more: true);

    [RelayCommand]
    private Task ShowAllHistoryAsync()
    {
        _historyPath = null;
        return LoadHistoryAsync(more: false);
    }

    /// <summary>Shows the history of one file.</summary>
    internal async Task ShowHistoryAsync(string path)
    {
        await RefreshAsync();
        _historyPath = path;
        if (TabIndex == 1)
        {
            await LoadHistoryAsync(more: false);
        }
        else
        {
            TabIndex = 1;
        }
    }

    /// <summary>Shows the changes of one file.</summary>
    internal async Task ShowChangesAsync(string path)
    {
        TabIndex = 0;
        await RefreshAsync();
        SelectedPending = Pending.FirstOrDefault(p => p.Change.Path == path);
        if (SelectedPending is null)
        {
            SelectedStaged = Staged.FirstOrDefault(p => p.Change.Path == path);
        }
    }

    [RelayCommand]
    private void Restore()
    {
        if (SelectedCommit is { } commit && SelectedCommitFile is { Status: not 'D' } file)
        {
            Question = new GitQuestion(
                [Strings.Format(Strings.GitRestoreQuestion, file.Path, commit.Hash[..7])], Strings.GitRestore,
                () => RunAsync<IGitRepositoryUseCases>((u, p, _, t) => u.RestoreAsync(p.Id, commit.Hash, file.Path, t), Strings.GitRestored, touchesFiles: true));
        }
    }

    [RelayCommand]
    private Task SwitchAsync() =>
        SelectedBranch is { IsCurrent: false } branch
            ? RunAsync<IGitBranchUseCases>((u, p, _, t) => u.SwitchAsync(p.Id, branch, t), Strings.Format(Strings.GitSwitched, branch.Name), touchesFiles: true)
            : Task.CompletedTask;

    [RelayCommand]
    private async Task CreateBranchAsync()
    {
        var name = NewBranch;
        if (!string.IsNullOrWhiteSpace(name)
            && await RunAsync<IGitBranchUseCases>((u, p, _, t) => u.CreateAsync(p.Id, name, t), Strings.Format(Strings.GitSwitched, name), touchesFiles: true))
        {
            NewBranch = string.Empty;
        }
    }

    [RelayCommand]
    private void DeleteBranch()
    {
        if (SelectedBranch is { IsCurrent: false, IsRemote: false } branch)
        {
            Question = new GitQuestion(
                [Strings.Format(Strings.GitDeleteBranchQuestion, branch.Name)], Strings.GitDeleteBranch,
                () => RunAsync<IGitBranchUseCases>((u, p, _, t) => u.DeleteAsync(p.Id, branch.Name, t), Strings.GitBranchDeleted));
        }
    }

    [RelayCommand]
    private Task MergeAsync() =>
        SelectedBranch is { IsCurrent: false } branch
            ? RunAsync<IGitBranchUseCases>((u, p, _, t) => u.MergeAsync(p.Id, branch.Name, t), Strings.GitMerged, touchesFiles: true)
            : Task.CompletedTask;

    private Task ResolveAsync(bool mine) =>
        SelectedPending is { Change.Conflict: true } item
            ? RunAsync<IGitConflictUseCases>((u, p, _, t) => u.ResolveAsync(p.Id, item.Change.Path, mine, t), Strings.GitResolved, touchesFiles: true)
            : Task.CompletedTask;

    [RelayCommand]
    private Task TakeMineAsync() => ResolveAsync(mine: true);

    [RelayCommand]
    private Task TakeTheirsAsync() => ResolveAsync(mine: false);

    [RelayCommand]
    private Task MarkResolvedAsync() =>
        SelectedPending is { Change.Conflict: true } item
            ? RunAsync<IGitConflictUseCases>((u, p, _, t) => u.MarkResolvedAsync(p.Id, item.Change.Path, t), Strings.GitResolved)
            : Task.CompletedTask;

    [RelayCommand]
    private Task ConcludeAsync() => RunAsync<IGitConflictUseCases>((u, p, _, t) => u.ConcludeAsync(p.Id, t), Strings.GitMerged);

    [RelayCommand]
    private void Abort() =>
        Question = new GitQuestion(
            [Strings.GitAbortQuestion], Strings.GitAbort,
            () => RunAsync<IGitConflictUseCases>((u, p, _, t) => u.AbortAsync(p.Id, t), Strings.GitAborted, touchesFiles: true));

    // ---- Clone ----

    [RelayCommand]
    private void StartClone() => IsCloning = true;

    [RelayCommand]
    private void CloseClone() => IsCloning = false;

    [RelayCommand]
    private async Task BrowseCloneFolderAsync()
    {
        if (await paths.PickFolderAsync(CancellationToken.None) is { } folder)
        {
            CloneFolder = folder;
        }
    }

    [RelayCommand]
    private async Task CloneAsync()
    {
        if (IsBusy || string.IsNullOrWhiteSpace(CloneAddress) || string.IsNullOrWhiteSpace(CloneFolder))
        {
            return;
        }

        var (address, folder) = (CloneAddress.Trim(), CloneFolder.Trim());
        IsBusy = true;
        StatusIsError = false;
        Status = Strings.WorkspaceRunning;
        using var cancellation = new CancellationTokenSource();
        _running = cancellation;
        var progress = (IProgress<string>)new Progress<string>(line => Status = line);
        var token = cancellation.Token;
        Result<GitClonePreview> downloaded;
        try
        {
            downloaded = await useCases.RunAsync<ICloneRepositoryUseCase, Result<GitClonePreview>>(u =>
                u.DownloadAsync(address, folder, progress.Report, token));
        }
        catch (OperationCanceledException)
        {
            Status = Strings.WorkspaceCancelled;
            return;
        }
        finally
        {
            _running = null;
            IsBusy = false;
        }

        if (downloaded.IsFailure)
        {
            Report(downloaded.Error!);
            return;
        }

        var preview = downloaded.Value;
        var clone = preview.Downloaded;
        List<string> lines = [Strings.Format(Strings.GitCloneSummary, clone.Files, clone.Bytes / 1024, clone.Folder)];
        if (clone.Links.Count > 0)
        {
            lines.Add(Strings.Format(Strings.GitCloneLinks, clone.Links.Count));
        }

        if (clone.Submodules.Count > 0)
        {
            lines.Add(Strings.Format(Strings.GitCloneSubmodules, clone.Submodules.Count));
        }

        if (clone.InvalidNames.Count > 0)
        {
            lines.Add(Strings.Format(Strings.GitCloneInvalid, string.Join(", ", clone.InvalidNames.Take(5))));
        }

        Status = string.Empty;
        Question = new GitQuestion(lines, Strings.GitCloneWrite, () => FinishCloneAsync(preview))
        {
            Decline = () => useCases.RunAsync<ICloneRepositoryUseCase, Result<Unit>>(u => u.DiscardAsync(preview, CancellationToken.None)),
        };
    }

    private async Task FinishCloneAsync(GitClonePreview preview)
    {
        IsBusy = true;
        Result<ProjectDto> project;
        try
        {
            project = await useCases.RunAsync<ICloneRepositoryUseCase, Result<ProjectDto>>(u => u.FinishAsync(preview, CancellationToken.None));
        }
        finally
        {
            IsBusy = false;
        }

        if (project.IsFailure)
        {
            Report(project.Error!);
            return;
        }

        IsCloning = false;
        CloneAddress = CloneFolder = string.Empty;
        await Opened(project.Value);
        Succeeded(Strings.GitCloned);
        await RefreshAsync();
    }
}
