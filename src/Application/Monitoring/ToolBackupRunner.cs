using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Monitoring;

/// <summary>A backup or restore by program, ready to be confirmed.</summary>
internal sealed record ToolBackupPlan(ToolBackupScript Script, string Executable, string Path, string WorkPath, bool Restore);

/// <summary>
/// The part of <see cref="BackupUseCases"/> for the connectors that use a program (ADR-MDA-059): builds the plan, runs it and
/// only gives the file its name after it was checked, so a failed backup leaves nothing that looks complete.
/// </summary>
internal static class ToolBackups
{
    public static Result<ToolBackupPlan> Plan(
        IToolBackupProvider provider, IExternalToolRunner runner, ConnectionProfile profile, string kind, string path, string? folder)
    {
        var restore = kind == BackupKinds.Restore;
        if (restore && !provider.CanRestore)
        {
            return Error.Unsupported("backup.restore_unsupported", "This connector is read only; restore with the database's own programs.");
        }

        if (string.IsNullOrWhiteSpace(path) || path.Any(char.IsControl) || !System.IO.Path.IsPathFullyQualified(path.Trim()))
        {
            return Error.Validation("backup.path_invalid", "Choose the full path of the backup file.");
        }

        var full = System.IO.Path.GetFullPath(path.Trim());
        var parent = System.IO.Path.GetDirectoryName(full);
        if (parent is null || !Directory.Exists(parent) || Directory.Exists(full))
        {
            return Error.Validation("backup.folder_missing", "The folder of the backup file does not exist.");
        }

        if (restore && !File.Exists(full))
        {
            return Error.Validation("backup.file_missing", "The backup file does not exist.");
        }

        var work = restore ? full : System.IO.Path.Combine(parent, $".{System.IO.Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        var built = provider.Build(profile, restore, work);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var executable = runner.Find(built.Value.Tools, folder);
        return executable is null
            ? Error.Validation("backup.tool_missing", "Program not found: " + string.Join(", ", built.Value.Tools))
            : new ToolBackupPlan(built.Value, executable, full, work, restore);
    }

    /// <summary>The command as the user sees it: with the final name and without any password.</summary>
    public static string Describe(ToolBackupPlan plan)
    {
        var arguments = plan.Script.Run.Arguments.Select(a => a.Replace(plan.WorkPath, plan.Path, StringComparison.Ordinal));
        var input = plan.Script.Run.InputFile is { } file ? " < " + file : string.Empty;
        return string.Join(" ", new[] { plan.Executable }.Concat(arguments).Select(a => a.Contains(' ', StringComparison.Ordinal) ? $"\"{a}\"" : a)) + input;
    }

    /// <summary>What a confirmation is tied to: the connection, the program, the command and, for a restore, the file itself.</summary>
    public static string HashText(ToolBackupPlan plan, ConnectionProfile profile)
    {
        var file = plan.Restore ? new FileInfo(plan.Path) : null;
        return string.Join(
            "\n",
            profile.Id.Value, profile.Endpoint, profile.DatabaseOrCatalog, Describe(plan), file?.Length, file?.LastWriteTimeUtc.Ticks);
    }

    private static async Task<bool> HasLineAsync(string path, IReadOnlyList<string> starts, CancellationToken cancellationToken)
    {
        await foreach (var line in File.ReadLinesAsync(path, cancellationToken))
        {
            var text = line.TrimStart();
            if (starts.Any(s => text.StartsWith(s, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    public static async Task<Result<BackupResultDto>> RunAsync(
        IExternalToolRunner runner, ToolBackupPlan plan, ReadOnlyMemory<char> password, CancellationToken cancellationToken)
    {
        var finished = false;
        try
        {
            if (plan.Restore && plan.Script.RejectedLineStarts is { } rejected && await HasLineAsync(plan.Script.Run.InputFile!, rejected, cancellationToken))
            {
                return new BackupResultDto(false, "backup.unsafe_file", "The file switches, creates or drops a database, so it was not restored.", null, null);
            }

            var run = await runner.RunAsync(plan.Executable, plan.Script.Run, password, cancellationToken);
            if (Failure(run) is { } failed)
            {
                return failed;
            }

            if (plan.Restore)
            {
                return new BackupResultDto(true, null, null, null, null);
            }

            var file = new FileInfo(plan.WorkPath);
            if (!file.Exists || file.Length == 0 || (plan.Script.ExpectedEnding is { } ending && !EndsWith(plan.WorkPath, ending)))
            {
                return new BackupResultDto(false, "backup.verify_failed", "The backup file is empty or incomplete.", false, null);
            }

            bool? verified = plan.Script.ExpectedEnding is null ? null : true;
            if (plan.Script.Verify is { } verify)
            {
                if (Failure(await runner.RunAsync(plan.Executable, verify, password, cancellationToken)) is { } unverified)
                {
                    return unverified;
                }

                verified = true;
            }

            File.Move(plan.WorkPath, plan.Path, overwrite: true);
            finished = true;
            return new BackupResultDto(true, null, null, verified, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new BackupResultDto(false, "backup.tool_io_failed", "A file of the backup could not be read or written.", null, null);
        }
        finally
        {
            if (!plan.Restore && !finished)
            {
                TryDelete(plan.WorkPath);
            }
        }
    }

    private static Result<BackupResultDto>? Failure(Result<ToolRunOutcome> run)
    {
        if (run.IsFailure)
        {
            return run.IsCancelled
                ? Result<BackupResultDto>.Cancelled()
                : (Result<BackupResultDto>)new BackupResultDto(false, run.Error!.Code, run.Error.Message, null, null);
        }

        return run.Value.ExitCode == 0
            ? null
            : (Result<BackupResultDto>)new BackupResultDto(false, "backup.tool_failed", run.Value.ErrorTail, null, null);
    }

    private static bool EndsWith(string path, string ending)
    {
        using var stream = File.OpenRead(path);
        stream.Seek(-Math.Min(stream.Length, 512), SeekOrigin.End);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Contains(ending, StringComparison.Ordinal);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover ".tmp" file is visible as such and never taken for a backup.
        }
    }
}
