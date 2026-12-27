using System.Diagnostics;
using MyDataAdministrator.Application.Contracts.Git;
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
}
