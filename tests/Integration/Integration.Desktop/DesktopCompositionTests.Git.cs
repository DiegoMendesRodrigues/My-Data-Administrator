using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Git;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>Git (ADR-MDA-086 and ADR-MDA-087) with the installed program.</summary>
public sealed partial class DesktopCompositionTests
{
    private Task<Result<GitOverviewDto>> GitOverview(Guid project) =>
        RunAsync<IGitRepositoryUseCases, Result<GitOverviewDto>>(u => u.GetAsync(project, Ct));

    private static async Task<GitLocation> LocationAsync(GitClient git, string root)
    {
        var found = await git.DetectAsync(null, Ct);
        Assert.SkipWhen(found.IsFailure, "Git is not installed.");
        return new GitLocation(found.Value.Executable, root);
    }

    private static void SetIdentity(string root) =>
        File.AppendAllText(Path.Combine(root, ".git", "config"), "\n[user]\n\tname = Teste\n\temail = teste@example.invalid\n[commit]\n\tgpgsign = false\n");

    private static void Write(string root, string name, string text)
    {
        var path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static void Ok(Result<Unit> result) => Assert.True(result.IsSuccess, result.Error?.Code + ": " + result.Error?.Message);

    private static async Task CommitAllAsync(GitClient git, GitLocation at, string message)
    {
        var status = (await git.GetStatusAsync(at, Ct)).Value;
        Ok(await git.StageAsync(at, [.. status.Changes.Select(c => c.Path)], Ct));
        Ok(await git.CommitAsync(at, message, Ct));
    }

    [Fact]
    public async Task Git_BaitsOfAHostileFolder_NeverRun()
    {
        var git = new GitClient();
        var root = Path.Combine(_directory, "hostile");
        Directory.CreateDirectory(root);
        var at = await LocationAsync(git, root);
        Ok(await git.InitAsync(at, Ct));
        SetIdentity(root);
        var marker = Path.Combine(_directory, "executed").Replace('\\', '/');
        var bait = $"echo x >> \"{marker}\"";
        var config = Path.Combine(root, ".git", "config");
        var clean = await File.ReadAllTextAsync(config, Ct);

        // Hooks of the repository, with an allowed configuration: they must not run.
        foreach (var hook in new[] { "pre-commit", "commit-msg", "post-commit", "post-checkout", "post-merge", "post-index-change", "reference-transaction", "pre-push" })
        {
            var path = Path.Combine(root, ".git", "hooks", hook);
            Write(Path.Combine(root, ".git", "hooks"), hook, "#!/bin/sh\n" + bait + "\n");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        Write(root, "a.sql", "SELECT 1;\n");
        Write(root, "bare/HEAD", "ref: refs/heads/main\n");
        Write(root, "bare/config", $"[core]\n\tbare = true\n\tfsmonitor = {bait.Replace("\"", "\\\"", StringComparison.Ordinal)}\n");
        await CommitAllAsync(git, at, "first");
        Ok(await git.SwitchAsync(at, "other", create: true, follow: null, Ct));
        Ok(await git.SwitchAsync(at, "main", create: false, follow: null, Ct));
        Assert.True((await git.InspectAsync(at, Ct)).Value.HasHooks);
        Assert.False(File.Exists(marker), "A hook of the repository ran.");

        // Each key that runs a program blocks every operation.
        var quoted = "\"" + bait.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
        var baits = new[]
        {
            $"[core]\n\tfsmonitor = {quoted}", $"[core]\n\tsshCommand = {quoted}", $"[filter \"x\"]\n\tclean = {quoted}\n\tsmudge = {quoted}",
            $"[diff]\n\texternal = {quoted}", $"[diff \"x\"]\n\ttextconv = {quoted}", $"[merge \"x\"]\n\tdriver = {quoted}",
            $"[hook \"x\"]\n\tcommand = {quoted}\n\tevent = pre-commit", $"[credential]\n\thelper = {quoted}", $"[alias]\n\tstatus = !{quoted}",
            "[include]\n\tpath = evil", "[url \"ext::sh\"]\n\tinsteadOf = https://", $"[remote \"origin\"]\n\tuploadpack = {quoted}",
            "[core]\n\tworktree = ../..",
        };
        Write(root, ".gitattributes", "*.sql filter=x diff=x merge=x\n");
        Write(root, "a.sql", "SELECT 2;\n");
        foreach (var entry in baits)
        {
            await File.WriteAllTextAsync(config, clean + "\n" + entry + "\n", Ct);
            var inspected = await git.InspectAsync(at, Ct);
            Assert.True(inspected.IsSuccess && inspected.Value.State == GitState.BlockedConfiguration, entry);
            Assert.True((await git.GetStatusAsync(at, Ct)).IsFailure, entry);
            Assert.True((await git.GetDiffAsync(at, new GitDiffRequest("a.sql", false), Ct)).IsFailure, entry);
            Assert.True((await git.StageAsync(at, ["a.sql"], Ct)).IsFailure, entry);
            Assert.True((await git.CommitAsync(at, "no", Ct)).IsFailure, entry);
            Assert.True((await git.SwitchAsync(at, "other", create: false, follow: null, Ct)).IsFailure, entry);
            Assert.True((await git.LogAsync(at, null, 0, Ct)).IsFailure, entry);
            Assert.False(File.Exists(marker), entry);
        }

        // A hook in the configuration can never be trusted.
        await File.WriteAllTextAsync(config, clean + "\n" + baits[6] + "\n", Ct);
        Assert.Null((await git.InspectAsync(at, Ct)).Value.ConfigurationHash);
    }

    [Fact]
    public async Task Git_ReplacingARemote_ReadsAgainWhatWasNeverSentToTheNewOne()
    {
        var git = new GitClient { AllowLocalRemotes = true };
        var folder = Path.Combine(_directory, "moved");
        Directory.CreateDirectory(folder);
        var at = await LocationAsync(git, folder);
        Ok(await git.InitAsync(at, Ct));
        SetIdentity(folder);
        Write(folder, "a.sql", "SELECT 1;\n");
        await CommitAllAsync(git, at, "primeiro");

        var remotes = new[] { Path.Combine(_directory, "old.git"), Path.Combine(_directory, "new.git") };
        foreach (var bare in remotes)
        {
            Directory.CreateDirectory(bare);
            using var process = System.Diagnostics.Process.Start(at.Executable, ["init", "--bare", "-b", "main", bare]);
            await process.WaitForExitAsync(Ct);
        }

        Ok(await git.AddRemoteAsync(at, "origin", remotes[0], Ct));
        Ok(await git.PushAsync(at, "origin", "main", null, Ct));
        Assert.Equal(0, (await git.GetUnpushedAsync(at, "origin", _ => { }, Ct)).Value.Commits);

        Ok(await git.ReplaceRemoteAsync(at, "origin", remotes[1], Ct));

        Assert.Equal(remotes[1], Assert.Single((await git.GetStatusAsync(at, Ct)).Value.Remotes).Url);
        Assert.Equal(1, (await git.GetUnpushedAsync(at, "origin", _ => { }, Ct)).Value.Commits);
    }

    [Theory]
    [InlineData("https://github.com/me/app.git", "me/app")]
    [InlineData("https://***@github.com/me/app", "me/app")]
    [InlineData("git@github.com:me/app.git", "me/app")]
    [InlineData("ssh://git@github.com/me/app", "me/app")]
    [InlineData("https://github.com.evil.example/me/app", null)]
    [InlineData("https://evil.example/github.com/me/app", null)]
    public void GitHubName_OfARemoteAddress(string address, string? name) =>
        Assert.Equal(name, MyDataAdministrator.Presentation.ViewModels.GitHosting.GitHubViewModel.RepositoryOf(address));

    [Fact]
    public async Task Git_TwoClones_ExchangeAndResolveAConflict()
    {
        var git = new GitClient { AllowLocalRemotes = true };
        var first = Path.Combine(_directory, "first");
        Directory.CreateDirectory(first);
        var at = await LocationAsync(git, first);
        Ok(await git.InitAsync(at, Ct));
        SetIdentity(first);
        Write(first, "relatório final.sql", "SELECT 1;\n");
        Write(first, "b.sql", "SELECT 'b';\n");
        await CommitAllAsync(git, at, "primeiro");

        var bare = Path.Combine(_directory, "bare.git");
        System.IO.Directory.CreateDirectory(bare);
        using (var process = System.Diagnostics.Process.Start(at.Executable, ["init", "--bare", "-b", "main", bare]))
        {
            await process.WaitForExitAsync(Ct);
        }

        Ok(await git.AddRemoteAsync(at, "origin", bare, Ct));
        Assert.Equal(1, (await git.GetUnpushedAsync(at, "origin", _ => { }, Ct)).Value.Commits);
        Ok(await git.PushAsync(at, "origin", "main", null, Ct));

        var second = Path.Combine(_directory, "second");
        var downloaded = await git.CloneAsync(at.Executable, bare, second, null, Ct);
        Assert.True(downloaded.IsSuccess, downloaded.Error?.Message);
        Assert.Equal(2, downloaded.Value.Files);
        Assert.False(Directory.Exists(second));
        Ok(await git.FinishCloneAsync(at.Executable, downloaded.Value, Ct));
        Assert.True(File.Exists(Path.Combine(second, "relatório final.sql")));
        var other = at with { Root = second };
        SetIdentity(second);

        Write(second, "relatório final.sql", "SELECT 2;\n");
        await CommitAllAsync(git, other, "do outro");
        Ok(await git.PushAsync(other, "origin", "main", null, Ct));

        Write(first, "relatório final.sql", "SELECT 3;\n");
        await CommitAllAsync(git, at, "meu");
        Assert.Equal("git.push_rejected", (await git.PushAsync(at, "origin", "main", null, Ct)).Error!.Code);
        Ok(await git.FetchAsync(at, "origin", null, Ct));
        Assert.Equal("git.conflicts", (await git.MergeAsync(at, "origin/main", onlyForward: false, Ct)).Error!.Code);
        var status = (await git.GetStatusAsync(at, Ct)).Value;
        Assert.Equal(GitOperation.Merge, status.Operation);
        Assert.Equal("relatório final.sql", Assert.Single(status.Changes, c => c.Conflict).Path);
        Ok(await git.ResolveAsync(at, "relatório final.sql", mine: false, Ct));
        Ok(await git.ConcludeMergeAsync(at, Ct));
        Assert.Equal("SELECT 2;", (await File.ReadAllTextAsync(Path.Combine(first, "relatório final.sql"), Ct)).Trim());

        File.Move(Path.Combine(first, "b.sql"), Path.Combine(first, "c d.sql"));
        Ok(await git.StageAsync(at, ["b.sql", "c d.sql"], Ct));
        var renamed = Assert.Single((await git.GetStatusAsync(at, Ct)).Value.Changes);
        Assert.Equal(('R', "b.sql", "c d.sql"), (renamed.Index, renamed.OldPath, renamed.Path));
        Ok(await git.CommitAsync(at, "renomear", Ct));
        var log = (await git.LogAsync(at, null, 0, Ct)).Value;
        Assert.Equal("renomear", log[0].Subject);
        var files = (await git.GetCommitFilesAsync(at, log[0].Hash, Ct)).Value;
        Assert.Equal("c d.sql", Assert.Single(files).Path);
    }

    [Fact]
    public async Task Git_PlantedSecret_IsPointedOutAndOnlyWhatWasShownIsCommitted()
    {
        var project = await CreateProjectAsync();
        var found = await new GitClient().DetectAsync(null, Ct);
        Assert.SkipWhen(found.IsFailure, "Git is not installed.");
        Assert.Equal(GitState.NotARepository, (await GitOverview(project.Id)).Value.Repository.State);
        Ok(await RunAsync<IGitRepositoryUseCases, Result<Unit>>(u => u.InitAsync(project.Id, Ct)));
        SetIdentity(project.RootPath);
        Write(project.RootPath, "Scripts/a.sql", "-- x\nCREATE USER u IDENTIFIED BY 's3nh4-plantada';\n");
        var overview = (await GitOverview(project.Id)).Value;
        Assert.Equal(GitState.Ready, overview.Repository.State);
        Ok(await RunAsync<IGitRepositoryUseCases, Result<Unit>>(u =>
            u.StageAsync(project.Id, [.. overview.Status!.Changes.Select(c => c.Path)], true, Ct)));

        var preview = (await RunAsync<IGitCommitUseCase, Result<GitCommitPreview>>(u => u.PrepareAsync(project.Id, Ct))).Value;
        var secret = Assert.Single(preview.Findings, f => f.Risk == PublicationRisk.Secret);
        Assert.Equal(("Scripts/a.sql", 2), (secret.Path, secret.Line));
        Assert.DoesNotContain("s3nh4", string.Join(' ', preview.Findings), StringComparison.Ordinal);

        // The stage changes after the preview: the token no longer serves.
        Write(project.RootPath, "Scripts/b.sql", "SELECT 1;\n");
        Ok(await RunAsync<IGitRepositoryUseCases, Result<Unit>>(u => u.StageAsync(project.Id, ["Scripts/b.sql"], true, Ct)));
        var stale = await RunAsync<IGitCommitUseCase, Result<Unit>>(u => u.CommitAsync(project.Id, "primeiro", preview.Token, Ct));
        Assert.Equal("git.confirmation_required", stale.Error!.Code);

        preview = (await RunAsync<IGitCommitUseCase, Result<GitCommitPreview>>(u => u.PrepareAsync(project.Id, Ct))).Value;
        Ok(await RunAsync<IGitCommitUseCase, Result<Unit>>(u => u.CommitAsync(project.Id, "primeiro", preview.Token, Ct)));
        Assert.Empty((await GitOverview(project.Id)).Value.Status!.Changes);

        // A binary file adds no line, and still changes what was shown. Hundreds of paths go at once.
        var binary = Path.Combine(project.RootPath, "Documentos", "a.bin");
        await File.WriteAllBytesAsync(binary, [0, 1, 2], Ct);
        var many = Enumerable.Range(0, 1_500).Select(i => $"Documentos/um nome bem comprido de arquivo {i:D5}.txt").ToArray();
        foreach (var name in many)
        {
            Write(project.RootPath, name, "x\n");
        }

        Ok(await RunAsync<IGitRepositoryUseCases, Result<Unit>>(u => u.StageAsync(project.Id, ["Documentos/a.bin", .. many], true, Ct)));
        preview = (await RunAsync<IGitCommitUseCase, Result<GitCommitPreview>>(u => u.PrepareAsync(project.Id, Ct))).Value;
        await File.WriteAllBytesAsync(binary, [0, 9, 9], Ct);
        Ok(await RunAsync<IGitRepositoryUseCases, Result<Unit>>(u => u.StageAsync(project.Id, ["Documentos/a.bin"], true, Ct)));
        stale = await RunAsync<IGitCommitUseCase, Result<Unit>>(u => u.CommitAsync(project.Id, "segundo", preview.Token, Ct));
        Assert.Equal("git.confirmation_required", stale.Error!.Code);
    }
}
