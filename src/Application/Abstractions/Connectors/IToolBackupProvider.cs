using System.Net;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>How the password reaches the program; never as an argument.</summary>
public enum ToolSecretFile
{
    /// <summary>No file: the password, if any, goes in <see cref="ToolInvocation.PasswordVariable"/>.</summary>
    None,

    /// <summary>A <c>[client]</c> options file of MySQL or MariaDB, passed as the first argument.</summary>
    MySqlOptions,

    /// <summary>A YAML configuration file of the MongoDB tools.</summary>
    MongoConfig,
}

/// <summary>One run of a program of the database vendor.</summary>
/// <param name="Arguments">Arguments, one per item; they never hold the password.</param>
/// <param name="Environment">Variables of the child process, without the password.</param>
/// <param name="PasswordVariable">Variable that receives the password, or <c>null</c>.</param>
/// <param name="SecretFile">A temporary private file that receives the password.</param>
/// <param name="InputFile">A file sent to the standard input, or <c>null</c>.</param>
/// <param name="CertificatesOption">
/// Start of an argument, such as <c>--ssl-ca=</c>, that receives a file with the root certificates this computer trusts, for a
/// program that verifies the server but does not read the store of the system.
/// </param>
/// <param name="CertificatesVariable">The same file in a variable of the child process.</param>
public sealed record ToolInvocation(
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string> Environment,
    string? PasswordVariable = null,
    ToolSecretFile SecretFile = ToolSecretFile.None,
    string? InputFile = null,
    string? CertificatesOption = null,
    string? CertificatesVariable = null);

/// <summary>A backup or restore made by a program: what runs and how the result is checked.</summary>
/// <param name="Tools">Program names without extension, in order of preference.</param>
/// <param name="Run">The backup or restore.</param>
/// <param name="Verify">A second run of the same program that checks the file, or <c>null</c>.</param>
/// <param name="ExpectedEnding">Text the backup file must end with, or <c>null</c>.</param>
/// <param name="RejectedLineStarts">A restore is refused when a line of its file begins with one of these, or <c>null</c>.</param>
public sealed record ToolBackupScript(
    IReadOnlyList<string> Tools,
    ToolInvocation Run,
    ToolInvocation? Verify = null,
    string? ExpectedEnding = null,
    IReadOnlyList<string>? RejectedLineStarts = null);

/// <summary>
/// Backup and restore with the client programs of the database (RF-MDA-054, ADR-MDA-059). The connector only builds the
/// arguments; the use case confirms and audits, and <see cref="IExternalToolRunner"/> runs the program.
/// </summary>
public interface IToolBackupProvider
{
    /// <summary>Key of the folder the user points to when the program is not in the path (one per family of programs).</summary>
    string Family { get; }

    /// <summary>Whether a restore is offered.</summary>
    bool CanRestore { get; }

    /// <summary>Program names of the backup or the restore, without extension, in order of preference.</summary>
    IReadOnlyList<string> Tools(bool restore);

    /// <summary>The run for <paramref name="path"/>; fails on a profile or a path the program cannot take.</summary>
    /// <param name="profile">The connection, with its real server address.</param>
    /// <param name="restore">Whether this is a restore.</param>
    /// <param name="path">The backup file.</param>
    /// <param name="tunnel">
    /// Local end of the SSH tunnel of the profile (ADR-MDA-088): the program connects there and still checks the real name
    /// where it can. A profile with a route is only ever run with it.
    /// </param>
    Result<ToolBackupScript> Build(ConnectionProfile profile, bool restore, string path, IPEndPoint? tunnel = null);
}

/// <summary>What a program left behind.</summary>
/// <param name="ExitCode">Zero on success.</param>
/// <param name="ErrorTail">The last lines of the error output, already without the password.</param>
public sealed record ToolRunOutcome(int ExitCode, string ErrorTail);

/// <summary>Finds and runs programs without a shell.</summary>
public interface IExternalToolRunner
{
    /// <summary>The full path of the first program found in <paramref name="folder"/> or in the absolute folders of the path.</summary>
    string? Find(IReadOnlyList<string> tools, string? folder);

    /// <summary>Runs one program; cancelling ends the whole process tree.</summary>
    Task<Result<ToolRunOutcome>> RunAsync(
        string executable, ToolInvocation invocation, ReadOnlyMemory<char> password, CancellationToken cancellationToken);
}

/// <summary>Checks of the values that become arguments of a program.</summary>
public static class ToolArguments
{
    /// <summary>Error of a value a program could read as an option or a connection string.</summary>
    public static Error InvalidName(string what) =>
        Error.Validation("backup.name_invalid", $"The {what} of the connection has characters the backup program cannot take.");

    /// <summary>Error of a connection without a database to copy.</summary>
    public static Error DatabaseRequired { get; } =
        Error.Validation("backup.database_required", "Choose the database in the connection before the backup.");

    /// <summary>Error of an authentication the program cannot use.</summary>
    public static Error AuthenticationUnsupported { get; } =
        Error.Unsupported("backup.auth_unsupported", "The backup program only takes a user name and a password.");

    /// <summary>Error of a profile that requires encryption the program cannot enforce.</summary>
    public static Error TlsUnsupported { get; } =
        Error.Unsupported("backup.tls_unsupported", "The connection requires encryption and the backup program cannot guarantee it.");

    /// <summary>Whether <paramref name="value"/> is safe as a whole argument or option value.</summary>
    public static bool IsSafe(string? value) =>
        string.IsNullOrEmpty(value) || (value[0] != '-' && !value.Any(char.IsControl));
}
