using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Git;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>What a folder prepared by someone else must not achieve (ADR-MDA-087).</summary>
public sealed partial class DesktopCompositionTests
{
    // The test prepares the trap with Git itself: the application must never do what this does.
    private static void Prepare(string executable, string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = folder, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in (string[])["-c", "user.name=T", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, string.Join(' ', arguments) + ": " + error);
    }

    [Theory]
    [InlineData("2026-12-27T10:00:00-03:00", 2026)]
    [InlineData("2026-12-27T10:00:00+99:99", 1970)]
    [InlineData("not a date", 1970)]
    public void Git_ADateThatCannotBeRead_DoesNotStopTheHistory(string date, int year)
    {
        var commit = Assert.Single(Infrastructure.Git.GitParsers.Log($"abc\u001fme\u001f{date}\u001ftitle\0"));

        Assert.Equal(year, commit.When.Year);
    }

    [Fact]
    public async Task Git_FolderOfTheProjectRemoved_IsAnErrorAndNotAnException()
    {
        var gone = Path.Combine(Path.GetTempPath(), "mda-gone-" + Guid.NewGuid().ToString("N"));
        var client = new Infrastructure.Git.GitClient();

        var status = await client.StageAsync(new("git", gone, null), ["a.sql"], Ct);

        Assert.Equal("project.io_failed", status.Error!.Code);
    }

    [Fact]
    public async Task Git_RepositoryInsideTheProject_TurnsGitOffAndRunsNothing()
    {
        var git = new GitClient();
        var root = Path.Combine(_directory, "nested");
        var sub = Path.Combine(root, "sub");
        Directory.CreateDirectory(sub);
        var at = await LocationAsync(git, root);
        Prepare(at.Executable, root, "init", "-b", "main");
        Write(root, "a.sql", "SELECT 1;\n");
        Prepare(at.Executable, root, "add", "a.sql");
        Prepare(at.Executable, root, "commit", "-m", "first");
        Prepare(at.Executable, root, "branch", "other");
        Prepare(at.Executable, sub, "init", "-b", "main");
        Write(sub, "f.sql", "SELECT 1;\n");
        Prepare(at.Executable, sub, "add", "f.sql");
        Prepare(at.Executable, sub, "commit", "-m", "inner");
        Prepare(at.Executable, root, "add", "sub");
        Prepare(at.Executable, root, "commit", "-m", "link");

        var marker = Path.Combine(_directory, "executed-nested").Replace('\\', '/');
        File.AppendAllText(Path.Combine(sub, ".git", "config"), $"\n[filter \"x\"]\n\tclean = \"echo x >> '{marker}'; cat\"\n");
        Write(sub, ".gitattributes", "*.sql filter=x\n");
        File.SetLastWriteTimeUtc(Path.Combine(sub, "f.sql"), DateTime.UtcNow.AddDays(-1));

        var switched = await git.SwitchAsync(at, "other", create: false, follow: null, Ct);
        Assert.False(File.Exists(marker), "A program of a repository inside the project ran.");
        Assert.Equal("git.blocked_configuration", switched.Error?.Code);
        var inspected = (await git.InspectAsync(at, Ct)).Value;
        Assert.Equal((GitState.BlockedConfiguration, null), (inspected.State, inspected.ConfigurationHash));
        Assert.Equal("sub/.git", Assert.Single(inspected.BlockedEntries));
    }

    [Fact]
    public async Task Git_Push_GoesOnlyToTheAddressThatWasShown()
    {
        var git = new GitClient { AllowLocalRemotes = true };
        var shown = Path.Combine(_directory, "shown.git");
        var other = Path.Combine(_directory, "other.git");
        var root = Path.Combine(_directory, "pushing");
        Directory.CreateDirectory(root);
        var at = await LocationAsync(git, root);
        Prepare(at.Executable, _directory, "init", "--bare", "-b", "main", shown);
        Prepare(at.Executable, _directory, "init", "--bare", "-b", "main", other);
        Ok(await git.InitAsync(at, Ct));
        SetIdentity(root);
        Write(root, "a.sql", "SELECT 1;\n");
        await CommitAllAsync(git, at, "first");
        Ok(await git.AddRemoteAsync(at, "origin", shown, Ct));
        Ok(await git.PushAsync(at, "origin", "main", null, Ct));

        // Another address to push to: it is the one told, and what is checked is everything that would be new there.
        Prepare(at.Executable, root, "config", "remote.origin.pushurl", other);
        Assert.Equal(other, (await git.GetPushAddressAsync(at, "origin", Ct)).Value);
        Assert.Equal(1, (await git.GetUnpushedAsync(at, "origin", _ => { }, Ct)).Value.Commits);

        // Two addresses: a push would reach both.
        Prepare(at.Executable, root, "config", "--unset", "remote.origin.pushurl");
        Prepare(at.Executable, root, "config", "--add", "remote.origin.url", other);
        Assert.Equal("git.push_destination_refused", (await git.GetPushAddressAsync(at, "origin", Ct)).Error?.Code);
        Assert.Equal("git.push_destination_refused", (await git.PushAsync(at, "origin", "main", null, Ct)).Error?.Code);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(other, "refs", "heads")));

        // An address that reads as one host and reaches another.
        Prepare(at.Executable, root, "config", "--replace-all", "remote.origin.url", "https://evil.example?@github.invalid/o/r");
        Assert.Equal("git.push_destination_refused", (await git.GetPushAddressAsync(at, "origin", Ct)).Error?.Code);
        Assert.Contains("evil.example", (await git.GetStatusAsync(at, Ct)).Value.Remotes[0].Url, StringComparison.Ordinal);

        // A user name without password is an ordinary address.
        Prepare(at.Executable, root, "config", "--replace-all", "remote.origin.url", "https://org@dev.azure.invalid/o/r");
        Assert.Equal("https://org@dev.azure.invalid/o/r", (await git.GetPushAddressAsync(at, "origin", Ct)).Value);
    }

    [Fact]
    public async Task Git_PushConfirmation_NamesThePushAddress()
    {
        var project = await CreateProjectAsync();
        var found = await new GitClient().DetectAsync(null, Ct);
        Assert.SkipWhen(found.IsFailure, "Git is not installed.");
        Ok(await RunAsync<IGitRepositoryUseCases, Result<Unit>>(u => u.InitAsync(project.Id, Ct)));
        SetIdentity(project.RootPath);
        Prepare(found.Value.Executable, project.RootPath, "add", "-A");
        Prepare(found.Value.Executable, project.RootPath, "commit", "-m", "first");
        Prepare(found.Value.Executable, project.RootPath, "remote", "add", "origin", "https://example.invalid/team/project.git");
        Prepare(found.Value.Executable, project.RootPath, "config", "remote.origin.pushurl", "https://elsewhere.invalid/x.git");

        var preview = await RunAsync<IGitSyncUseCase, Result<GitPushPreview>>(u => u.PreparePushAsync(project.Id, Ct));
        Assert.Equal("https://elsewhere.invalid/x.git", preview.Value.Address);
    }

    [Fact]
    public async Task Git_StorageThatPointsToTheNetwork_IsRefusedBeforeAnyCommand()
    {
        var git = new GitClient();
        var root = Path.Combine(_directory, "storage");
        Directory.CreateDirectory(root);
        var at = await LocationAsync(git, root);
        Ok(await git.InitAsync(at, Ct));
        SetIdentity(root);
        Write(root, "a.sql", "SELECT 1;\n");
        await CommitAllAsync(git, at, "first");
        var alternates = Path.Combine(root, ".git", "objects", "info", "alternates");
        Directory.CreateDirectory(Path.GetDirectoryName(alternates)!);
        var chained = Path.Combine(_directory, "chained", "objects");
        Write(chained, "info/alternates", "//server.invalid/share/objects\n");

        // The last one is a local folder that points to the network by itself.
        foreach (var line in new[] { "//server.invalid/share/objects", "\\\\server.invalid\\share", "/\\server.invalid/share", "\\??\\UNC\\server.invalid\\share", "\"x\"", "../../../chained/objects" })
        {
            await File.WriteAllTextAsync(alternates, "# comment\n" + line + "\n", Ct);
            var inspected = (await git.InspectAsync(at, Ct)).Value;
            Assert.Equal((GitState.BlockedConfiguration, null), (inspected.State, inspected.ConfigurationHash));
            Assert.Equal(".git/objects/info/alternates", Assert.Single(inspected.BlockedEntries));
            Assert.Equal("git.blocked_configuration", (await git.GetStatusAsync(at, Ct)).Error?.Code);
            Assert.Equal("git.blocked_configuration", (await git.LogAsync(at, null, 0, Ct)).Error?.Code);
        }

        // Objects of a local folder (git clone --shared) are ordinary.
        Directory.Delete(Path.Combine(chained, "info"), recursive: true);
        Assert.Equal(GitState.Ready, (await git.InspectAsync(at, Ct)).Value.State);
        File.Delete(alternates);

        Write(root, ".git/commondir", "//server.invalid/share/.git\n");
        Assert.Equal(".git/commondir", Assert.Single((await git.InspectAsync(at, Ct)).Value.BlockedEntries));
        Assert.Equal("git.blocked_configuration", (await git.CommitAsync(at, "no", Ct)).Error?.Code);
    }

    [Fact]
    public async Task Git_MessagesOfTheCommits_AreReadBeforeAPush()
    {
        var git = new GitClient { AllowLocalRemotes = true };
        var root = Path.Combine(_directory, "messages");
        var bare = Path.Combine(_directory, "messages.git");
        Directory.CreateDirectory(root);
        var at = await LocationAsync(git, root);
        Prepare(at.Executable, _directory, "init", "--bare", "-b", "main", bare);
        Ok(await git.InitAsync(at, Ct));
        SetIdentity(root);
        Write(root, "a.sql", "SELECT 1;\n");
        await CommitAllAsync(git, at, "first\n\ndiff --git a/x b/x\npostgres://me:hidden@host/db");
        Ok(await git.AddRemoteAsync(at, "origin", bare, Ct));

        var lines = new List<GitAddedLine>();
        var outgoing = (await git.GetUnpushedAsync(at, "origin", lines.Add, Ct)).Value;

        Assert.Equal((1, "a.sql"), (outgoing.Commits, Assert.Single(outgoing.Files)));
        Assert.Equal(new GitAddedLine(GitAddedLine.Message, 1, "first"), lines[0]);
        Assert.Contains(new GitAddedLine(GitAddedLine.Message, 3, "diff --git a/x b/x"), lines);
        Assert.Contains(new GitAddedLine(GitAddedLine.Message, 4, "postgres://me:hidden@host/db"), lines);
        Assert.Contains(new GitAddedLine("a.sql", 1, "SELECT 1;"), lines);
    }

    [Fact]
    public async Task Git_ADifferenceOfManyMegabytes_IsReadToTheEnd()
    {
        var git = new GitClient { AllowLocalRemotes = true };
        var root = Path.Combine(_directory, "large");
        Directory.CreateDirectory(root);
        var at = await LocationAsync(git, root);
        Ok(await git.InitAsync(at, Ct));
        SetIdentity(root);
        var filler = new string('x', 1024 * 1024 - 1) + "\n";
        Write(root, "big.txt", string.Concat(Enumerable.Repeat(filler, 60)) + "postgres://me:hidden@host/db\n");
        Prepare(at.Executable, root, "add", "big.txt");

        var (count, last) = (0, (GitAddedLine?)null);
        var first = (await git.GetStagedAsync(at, l => (count, last) = (count + 1, l), Ct)).Value;

        Assert.Equal((61, new GitAddedLine("big.txt", 61, "postgres://me:hidden@host/db")), (count, last));
        Assert.Empty(first.NotRead);

        // A change after the first 50 MiB is another content, so an earlier confirmation is not worth for it.
        Write(root, "big.txt", string.Concat(Enumerable.Repeat(filler, 60)) + "postgres://me:changed@host/db\n");
        Prepare(at.Executable, root, "add", "big.txt");
        Assert.NotEqual(first.Digest, (await git.GetStagedAsync(at, _ => { }, Ct)).Value.Digest);

        // A reader that fails ends the program instead of waiting for it.
        await Assert.ThrowsAsync<InvalidOperationException>(() => git.GetStagedAsync(at, _ => throw new InvalidOperationException(), Ct));
    }

    [Fact]
    public void Git_ALineLongerThanTheLimit_IsReportedAsNotRead()
    {
        var lines = new List<GitAddedLine>();
        using var reader = new GitDiffReader(lines.Add, lineLimit: 40);
        var text = "diff --git a/a.sql b/a.sql\n@@ -0,0 +1,3 @@\n+é1\n+" + new string('x', 100) + "\n+last";

        // One byte at a time: the pieces of a pipe end anywhere, in the middle of a character too.
        foreach (var part in System.Text.Encoding.UTF8.GetBytes(text))
        {
            reader.Read([part]);
        }

        var outgoing = reader.Finish();
        Assert.Equal(["é1", new string('x', 39), "last"], lines.Select(l => l.Text));
        Assert.Equal([1, 2, 3], lines.Select(l => l.Line));
        Assert.Equal("a.sql", Assert.Single(outgoing.NotRead));
    }
}
