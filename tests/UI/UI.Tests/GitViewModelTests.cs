using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Git;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The Git page acts only on the project it shows (RF-MDA-060).</summary>
public sealed class GitViewModelTests
{
    private static readonly ProjectDto First = new(Guid.NewGuid(), "a", "a", DateTimeOffset.UnixEpoch);
    private static readonly ProjectDto Second = new(Guid.NewGuid(), "b", "b", DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task AnAnswerGivenAfterAnotherProjectWasOpened_DoesNotReachItsFiles()
    {
        var git = new FakeGit();
        var open = First;
        var page = New(git, () => open);
        await page.RefreshAsync();
        page.SelectedPending = Assert.Single(page.Pending);
        page.DiscardCommand.Execute(null);
        Assert.True(page.HasQuestion);

        open = Second;
        await page.AnswerCommand.ExecuteAsync(null);

        Assert.Empty(git.Discarded);
        Assert.False(page.HasQuestion);
    }

    [Fact]
    public async Task WhatWasChosenInOneProject_IsNotDiscardedInAnother()
    {
        var git = new FakeGit();
        var open = First;
        var page = New(git, () => open);
        await page.RefreshAsync();
        page.SelectedPending = Assert.Single(page.Pending);

        open = Second;
        page.DiscardCommand.Execute(null);
        await page.AnswerCommand.ExecuteAsync(null);

        Assert.Empty(git.Discarded);
    }

    [Fact]
    public async Task TheAnswerInTheSameProject_Runs()
    {
        var git = new FakeGit();
        var page = New(git, () => First);
        await page.RefreshAsync();
        page.SelectedPending = Assert.Single(page.Pending);
        page.DiscardCommand.Execute(null);

        await page.AnswerCommand.ExecuteAsync(null);

        Assert.Equal((First.Id, "x.sql"), Assert.Single(git.Discarded));
    }

    [Fact]
    public async Task ASlowDifference_DoesNotReplaceTheOneChosenAfterIt()
    {
        var git = new FakeGit { Slow = new TaskCompletionSource() };
        var page = New(git, () => First);
        await page.RefreshAsync();
        page.SelectedPending = new GitChangeItem(new GitFileChange("slow.sql", null, ' ', 'M', false), false);
        page.SelectedPending = new GitChangeItem(new GitFileChange("fast.sql", null, ' ', 'M', false), false);

        git.Slow.SetResult();
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal("fast.sql", Assert.Single(page.Diff).Text);
    }

    private static GitViewModel New(FakeGit git, Func<ProjectDto?> project) => new(new Runner(git), new NoPicker()) { Project = project };

    private sealed class Runner(FakeGit git) : IUseCaseRunner
    {
        public Task<TResult> RunAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action)
            where TUseCase : notnull => action((TUseCase)(object)git);
    }

    private sealed class NoPicker : IPathPickerService
    {
        public Task<string?> PickSaveAsync(string suggestedName, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<string?> PickOpenAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<string?> PickFolderAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class FakeGit : IGitRepositoryUseCases
    {
        public List<(Guid Project, string Path)> Discarded { get; } = [];

        public TaskCompletionSource? Slow { get; init; }

        public Task<Result<GitOverviewDto>> GetAsync(Guid projectId, CancellationToken cancellationToken) =>
            Task.FromResult(Result<GitOverviewDto>.Success(new GitOverviewDto(
                new GitRepositoryDto(GitState.Ready, "2.50.0", [], null, false),
                new GitStatusDto("main", false, true, null, 0, 0, GitOperation.None, [new GitFileChange("x.sql", null, ' ', 'M', false)], []))));

        public Task<Result<Unit>> DiscardAsync(Guid projectId, IReadOnlyList<string> paths, CancellationToken cancellationToken)
        {
            Discarded.AddRange(paths.Select(p => (projectId, p)));
            return Task.FromResult(Result.Success());
        }

        public async Task<Result<GitDiffDto>> GetDiffAsync(Guid projectId, GitDiffRequest request, CancellationToken cancellationToken)
        {
            if (request.Path == "slow.sql")
            {
                await Slow!.Task;
            }

            return new GitDiffDto(request.Path, false);
        }

        public Task<Result<string>> GetFolderAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> SetFolderAsync(string folder, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> InitAsync(Guid projectId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> TrustAsync(Guid projectId, string configurationHash, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> StageAsync(Guid projectId, IReadOnlyList<string> paths, bool stage, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<GitCommitDto>>> LogAsync(Guid projectId, string? path, int skip, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<GitCommitFileDto>>> GetCommitFilesAsync(Guid projectId, string commit, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> RestoreAsync(Guid projectId, string commit, string path, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
