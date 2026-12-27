using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.GitHosting;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.GitHosting;

/// <summary>A change waiting for the answer of the user.</summary>
public sealed record GitHubQuestion(HostedChangePreview Preview, string Text);

/// <summary>A repository as it is listed.</summary>
public sealed record GitHubRepositoryItem(HostedRepositoryDto Repository, bool IsLinked)
{
    /// <summary>Owner and name.</summary>
    public string Name => Repository.FullName;

    /// <summary>Visibility and archive.</summary>
    public string Detail => (Repository.IsPrivate ? Strings.GitHubPrivate : Strings.GitHubPublic)
        + (Repository.IsArchived ? " · " + Strings.GitHubArchived : string.Empty);
}

/// <summary>The accounts and repositories of GitHub (RF-MDA-066 to 069).</summary>
public sealed partial class GitHubViewModel(IUseCaseRunner useCases) : PageViewModel
{
    private IReadOnlyList<HostedRepositoryDto> _all = [];
    private string? _linkedName;
    private string? _origin;

    [GeneratedRegex(
        @"^(?:(?:https|ssh)://(?:[^/@]*@)?github\.com/|[^/@:]+@github\.com:)(?<name>[^/]+/[^/]+?)(?:\.git)?/?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Address();

    /// <summary>The <c>owner/name</c> of an address of github.com; null for any other.</summary>
    public static string? RepositoryOf(string address) => Address().Match(address) is { Success: true } match ? match.Groups["name"].Value : null;

    /// <summary>Where the open project sends to; empty without a project or a remote.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLink))]
    private string _linkText = string.Empty;

    /// <summary>Whether there is something to say about the link.</summary>
    public bool HasLink => LinkText.Length > 0;

    /// <summary>The question before the remote of the project is replaced.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReplaceQuestion))]
    private string _replaceQuestion = string.Empty;

    /// <summary>Whether that question is waiting.</summary>
    public bool HasReplaceQuestion => ReplaceQuestion.Length > 0;

    /// <summary>Whether the chosen repository can still be linked.</summary>
    public bool CanLink => Selected is { IsLinked: false };

    /// <inheritdoc />
    public override string Title => "GitHub";

    /// <summary>Opens the clone form of the Git page with an address; set by the shell.</summary>
    internal Action<string> CloneFrom { get; set; } = _ => { };

    /// <summary>The open project; set by the shell.</summary>
    internal Func<ProjectDto?> Project { get; set; } = () => null;

    /// <summary>Connected accounts.</summary>
    public ObservableCollection<GitHostAccountDto> Accounts { get; } = [];

    /// <summary>Repositories that match the filter.</summary>
    public ObservableCollection<GitHubRepositoryItem> Repositories { get; } = [];

    /// <summary>The token being typed; cleared once used.</summary>
    [ObservableProperty]
    private string _token = string.Empty;

    /// <summary>The account in use.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAccount))]
    private GitHostAccountDto? _account;

    /// <summary>Whether an account is chosen.</summary>
    public bool HasAccount => Account is not null;

    /// <summary>Text the repositories must contain.</summary>
    [ObservableProperty]
    private string _filter = string.Empty;

    /// <summary>The chosen repository.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyPropertyChangedFor(nameof(CanAdminister))]
    [NotifyPropertyChangedFor(nameof(CanLink))]
    private GitHubRepositoryItem? _selected;

    /// <summary>Whether a repository is chosen.</summary>
    public bool HasSelection => Selected is not null;

    /// <summary>Whether the settings of the chosen repository may be changed.</summary>
    public bool CanAdminister => Selected?.Repository.CanAdminister == true;

    /// <summary>New name of the chosen repository.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Description of the chosen repository.</summary>
    [ObservableProperty]
    private string _description = string.Empty;

    /// <summary>Default branch of the chosen repository.</summary>
    [ObservableProperty]
    private string _defaultBranch = string.Empty;

    /// <summary>Name of a new repository.</summary>
    [ObservableProperty]
    private string _newName = string.Empty;

    /// <summary>Description of a new repository.</summary>
    [ObservableProperty]
    private string _newDescription = string.Empty;

    /// <summary>Organization of a new repository; empty is the account.</summary>
    [ObservableProperty]
    private string _newOrganization = string.Empty;

    /// <summary>Whether a new repository is private.</summary>
    [ObservableProperty]
    private bool _newIsPrivate = true;

    /// <summary>The question waiting for an answer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasQuestion))]
    [NotifyPropertyChangedFor(nameof(NeedsName))]
    private GitHubQuestion? _question;

    /// <summary>Whether there is a question.</summary>
    public bool HasQuestion => Question is not null;

    /// <summary>Whether the name of the repository must be typed.</summary>
    public bool NeedsName => Question?.Preview.Change.Action == HostedRepositoryAction.Delete;

    /// <summary>The name typed to confirm a deletion.</summary>
    [ObservableProperty]
    private string _typedName = string.Empty;

    /// <summary>Whether a request is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isBusy;

    /// <summary>Whether actions are accepted.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>The outcome of the last action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string _status = string.Empty;

    /// <summary>Whether there is an outcome.</summary>
    public bool HasStatus => Status.Length > 0;

    /// <summary>Whether the outcome is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        await ReadLinkAsync();
        await LoadAccountsAsync();
    }

    partial void OnFilterChanged(string value) => Show();

    partial void OnSelectedChanged(GitHubRepositoryItem? value)
    {
        Name = value?.Repository.Name ?? string.Empty;
        Description = value?.Repository.Description ?? string.Empty;
        DefaultBranch = value?.Repository.DefaultBranch ?? string.Empty;
        Question = null;
        ReplaceQuestion = string.Empty;
    }

    // A list or a question of one account never stays on screen for another.
    partial void OnAccountChanged(GitHostAccountDto? value)
    {
        _all = [];
        Show();
        Question = null;
        if (value is not null)
        {
            _ = RefreshAsync();
        }
    }

    private async Task LoadAccountsAsync()
    {
        var listed = await useCases.RunAsync<IGitHostAccountUseCases, Result<IReadOnlyList<GitHostAccountDto>>>(u => u.ListAsync(CancellationToken.None));
        if (listed.IsFailure)
        {
            Fail(listed.Error!);
            return;
        }

        var chosen = Account?.Id;
        if (!Accounts.SequenceEqual(listed.Value))
        {
            Accounts.Clear();
            foreach (var account in listed.Value)
            {
                Accounts.Add(account);
            }
        }

        Account = Accounts.FirstOrDefault(a => a.Id == chosen) ?? Accounts.FirstOrDefault();
    }

    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (IsBusy || Token.Length == 0)
        {
            return;
        }

        var token = Token;
        Token = string.Empty;
        IsBusy = true;
        var connected = await useCases.RunAsync<IGitHostAccountUseCases, Result<GitHostAccountDto>>(u => u.ConnectAsync(token, CancellationToken.None));
        IsBusy = false;
        if (connected.IsFailure)
        {
            Fail(connected.Error!);
            return;
        }

        Succeed(string.Format(Strings.GitHubConnected, connected.Value.Login));
        await LoadAccountsAsync();
        Account = Accounts.FirstOrDefault(a => a.Id == connected.Value.Id);
    }

    [RelayCommand]
    private async Task RemoveAccountAsync()
    {
        if (IsBusy || Account is not { } account)
        {
            return;
        }

        IsBusy = true;
        var removed = await useCases.RunAsync<IGitHostAccountUseCases, Result<Unit>>(u => u.RemoveAsync(account.Id, CancellationToken.None));
        IsBusy = false;
        if (removed.IsFailure)
        {
            Fail(removed.Error!);
            return;
        }

        Succeed(Strings.GitHubRemoved);
        Account = null;
        await LoadAccountsAsync();
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (Account is not { } account)
        {
            return;
        }

        IsBusy = true;
        var listed = await useCases.RunAsync<IHostedRepositoryUseCases, Result<HostedRepositoryListDto>>(u => u.ListAsync(account.Id, CancellationToken.None));
        if (Account?.Id != account.Id)
        {
            // Another account has its own refresh; with none chosen, nothing else clears the flag.
            IsBusy = Account is not null;
            return;
        }

        IsBusy = false;
        if (listed.IsFailure)
        {
            Fail(listed.Error!);
            return;
        }

        _all = listed.Value.Repositories;
        await ReadLinkAsync();
        Show();
        if (listed.Value.Truncated)
        {
            Succeed(Strings.GitHubTruncated);
        }
    }

    [RelayCommand]
    private void Clone()
    {
        if (Selected is { } selected)
        {
            CloneFrom(selected.Repository.CloneUrl);
        }
    }

    [RelayCommand]
    private async Task LinkToProjectAsync()
    {
        if (IsBusy || Selected is not { IsLinked: false } selected)
        {
            return;
        }

        if (Project() is not { } project)
        {
            Fail(Error.Validation("githost.no_project", Strings.GitHubNoProject));
            return;
        }

        // A project that already sends somewhere is only moved after the user says so.
        await ReadLinkAsync();
        if (_origin is { } origin)
        {
            Status = string.Empty;
            ReplaceQuestion = string.Format(Strings.GitHubAskReplace, project.Name, _linkedName ?? origin, selected.Name);
            return;
        }

        await LinkAsync();
    }

    [RelayCommand]
    private async Task LinkAsync()
    {
        ReplaceQuestion = string.Empty;
        if (IsBusy || Selected is not { } selected || Project() is not { } project)
        {
            return;
        }

        IsBusy = true;
        var linked = await useCases.RunAsync<IGitBranchUseCases, Result<Unit>>(
            u => u.SetRemoteAsync(project.Id, selected.Repository.CloneUrl, CancellationToken.None));
        IsBusy = false;
        if (linked.IsFailure)
        {
            Fail(linked.Error!);
            return;
        }

        await ReadLinkAsync();
        Show();
        Succeed(string.Format(Strings.GitHubLinked, project.Name));
    }

    [RelayCommand]
    private void KeepRemote() => ReplaceQuestion = string.Empty;

    // The link is the "origin" of the Git repository of the project, so it is still there after the application closes.
    private async Task ReadLinkAsync()
    {
        _origin = _linkedName = null;
        if (Project() is { } project)
        {
            var overview = await useCases.RunAsync<IGitRepositoryUseCases, Result<GitOverviewDto>>(u => u.GetAsync(project.Id, CancellationToken.None));
            if (overview.IsSuccess && overview.Value.Status is { } status)
            {
                _origin = status.Remotes.FirstOrDefault(r => r.Name == "origin")?.Url;
                _linkedName = _origin is null ? null : RepositoryOf(_origin);
            }

            LinkText = _origin is null ? string.Empty : string.Format(Strings.GitHubProjectLinked, project.Name, _linkedName ?? _origin);
        }
        else
        {
            LinkText = string.Empty;
        }
    }

    [RelayCommand]
    private Task CreateAsync() => Account is { } account
        ? AskAsync(new HostedRepositoryChange(
            account.Id, HostedRepositoryAction.Create, NewName.Trim(), NewDescription.Trim(),
            NewOrganization.Trim() is { Length: > 0 } organization ? organization : null, NewIsPrivate))
        : Task.CompletedTask;

    [RelayCommand]
    private Task ChangeAsync(string action)
    {
        if (Account is not { } account || Selected is not { } selected || !Enum.TryParse<HostedRepositoryAction>(action, out var parsed))
        {
            return Task.CompletedTask;
        }

        var value = parsed switch
        {
            HostedRepositoryAction.Rename => Name.Trim(),
            HostedRepositoryAction.SetDescription => Description.Trim(),
            HostedRepositoryAction.SetDefaultBranch => DefaultBranch.Trim(),
            _ => string.Empty,
        };
        return AskAsync(new HostedRepositoryChange(account.Id, parsed, selected.Repository.FullName, value));
    }

    private async Task AskAsync(HostedRepositoryChange change)
    {
        if (IsBusy)
        {
            return;
        }

        var prepared = await useCases.RunAsync<IHostedRepositoryUseCases, Result<HostedChangePreview>>(u => u.PrepareAsync(change, CancellationToken.None));
        if (prepared.IsFailure)
        {
            Fail(prepared.Error!);
            return;
        }

        Status = string.Empty;
        TypedName = string.Empty;
        Question = new GitHubQuestion(prepared.Value, Describe(change));
    }

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (IsBusy || Question is not { } question)
        {
            return;
        }

        var typed = TypedName;
        if (NeedsName && !string.Equals(typed.Trim(), question.Preview.Change.Repository, StringComparison.Ordinal))
        {
            Fail(Error.Validation("githost.name_mismatch", Strings.ErrorGitHubNameMismatch));
            return;
        }

        Question = null;
        IsBusy = true;
        var applied = await useCases.RunAsync<IHostedRepositoryUseCases, Result<Unit>>(u => u.ApplyAsync(question.Preview, typed, CancellationToken.None));
        IsBusy = false;
        if (applied.IsFailure)
        {
            Fail(applied.Error!);
            return;
        }

        NewName = NewDescription = string.Empty;
        await RefreshAsync();
        Succeed(Strings.GitHubDone);
    }

    [RelayCommand]
    private void Decline() => Question = null;

    private static string Describe(HostedRepositoryChange change) => change.Action switch
    {
        HostedRepositoryAction.Create => string.Format(
            change.IsPrivate ? Strings.GitHubAskCreatePrivate : Strings.GitHubAskCreatePublic,
            change.Organization is null ? change.Repository : change.Organization + "/" + change.Repository),
        HostedRepositoryAction.Rename => string.Format(Strings.GitHubAskRename, change.Repository, change.Value),
        HostedRepositoryAction.SetDescription => string.Format(Strings.GitHubAskDescription, change.Repository),
        HostedRepositoryAction.SetDefaultBranch => string.Format(Strings.GitHubAskBranch, change.Repository, change.Value),
        HostedRepositoryAction.MakePrivate => string.Format(Strings.GitHubAskPrivate, change.Repository),
        HostedRepositoryAction.MakePublic => string.Format(Strings.GitHubAskPublic, change.Repository),
        HostedRepositoryAction.Archive => string.Format(Strings.GitHubAskArchive, change.Repository),
        HostedRepositoryAction.Unarchive => string.Format(Strings.GitHubAskUnarchive, change.Repository),
        _ => string.Format(Strings.GitHubAskDelete, change.Repository),
    };

    private void Show()
    {
        // The linked one comes first and is chosen when nothing else was.
        var chosen = Selected?.Repository.FullName ?? _linkedName;
        Repositories.Clear();
        foreach (var item in _all.Where(r => r.FullName.Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase))
                     .Select(r => new GitHubRepositoryItem(r, string.Equals(r.FullName, _linkedName, StringComparison.OrdinalIgnoreCase)))
                     .OrderByDescending(i => i.IsLinked))
        {
            Repositories.Add(item);
        }

        Selected = Repositories.FirstOrDefault(r => string.Equals(r.Name, chosen, StringComparison.OrdinalIgnoreCase));
    }

    private void Succeed(string message)
    {
        StatusIsError = false;
        Status = message;
    }

    private void Fail(Error error)
    {
        StatusIsError = true;
        Status = ErrorTexts.Describe(error.Code, error.Message);
    }
}
