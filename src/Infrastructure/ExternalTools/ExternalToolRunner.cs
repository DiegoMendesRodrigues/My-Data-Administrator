using System.ComponentModel;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Processes;

namespace MyDataAdministrator.Infrastructure.ExternalTools;

/// <summary>
/// Runs the backup programs of the database vendors (ADR-MDA-059): only by full path, without a shell, with the password in the
/// child's environment or in a private temporary file. It downloads nothing; see <see cref="ToolPackageInstaller"/>.
/// </summary>
internal sealed class ExternalToolRunner(string temporaryDirectory, string? toolsDirectory = null) : IExternalToolRunner
{
    private const int ErrorTailLength = 2_000;

    // Credentials and options of the user's shell must not mix with the ones of the profile.
    private static readonly string[] InheritedPrefixes = ["PG", "MYSQL", "MARIADB", "ISC_", "REDISCLI_", "VALKEYCLI_"];

    // Where the Windows installers put the programs; only under "Program Files", which a common user cannot write to.
    private static readonly string[] InstallFolders =
    [
        @"MySQL\MySQL Server *\bin", @"MySQL\MySQL Workbench *", @"MariaDB *\bin", @"PostgreSQL\*\bin",
        @"Firebird\Firebird_*", @"MongoDB\Tools\*\bin", "Redis",
    ];

    public string? Find(IReadOnlyList<string> tools, string? folder) =>
        (folder is null ? null : Find(tools, folder, null, File.Exists, OperatingSystem.IsWindows()))
        ?? (OperatingSystem.IsWindows() && toolsDirectory is not null
            ? Find(tools, null, string.Join(';', ToolPackageInstaller.Downloaded(toolsDirectory)), File.Exists, windows: true)
            : null)
        ?? Find(tools, null, Environment.GetEnvironmentVariable("PATH"), File.Exists, OperatingSystem.IsWindows())
        ?? (OperatingSystem.IsWindows()
            ? Find(tools, null, string.Join(';', Installed(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles))), File.Exists, windows: true)
            : null);

    /// <summary>The install folders that exist under <paramref name="programFiles"/>, newest version first.</summary>
    internal static IEnumerable<string> Installed(string programFiles)
    {
        foreach (var pattern in InstallFolders)
        {
            IEnumerable<string> found = [programFiles];
            foreach (var part in pattern.Split('\\'))
            {
                found = found.SelectMany(parent => Subfolders(parent, part)).ToArray();
            }

            foreach (var path in found.OrderByDescending(VersionOf))
            {
                yield return path;
            }
        }
    }

    private static string[] Subfolders(string parent, string pattern)
    {
        try
        {
            return Directory.Exists(parent) ? Directory.GetDirectories(parent, pattern) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static Version VersionOf(string path)
    {
        var numbers = System.Text.RegularExpressions.Regex.Matches(path, @"\d+").Select(m => int.TryParse(m.Value, out var n) ? n : 0).Take(4).ToList();
        while (numbers.Count < 4)
        {
            numbers.Add(0);
        }

        return new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    internal static string? Find(IReadOnlyList<string> tools, string? folder, string? searchPath, Func<string, bool> exists, bool windows) =>
        ProgramLocator.Find(tools, folder, searchPath, exists, windows);

    public async Task<Result<ToolRunOutcome>> RunAsync(
        string executable, ToolInvocation invocation, ReadOnlyMemory<char> password, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(executable);
        ArgumentNullException.ThrowIfNull(invocation);
        string? secretPath = null;
        string? certificatesPath = null;
        try
        {
            var environment = new Dictionary<string, string>(invocation.Environment, StringComparer.Ordinal);
            var arguments = new List<string>(invocation.Arguments);
            if (invocation.PasswordVariable is { } variable && !password.IsEmpty)
            {
                environment[variable] = new string(password.Span);
            }

            if (invocation.SecretFile != ToolSecretFile.None && !password.IsEmpty)
            {
                secretPath = await WriteSecretFileAsync(invocation.SecretFile, password, cancellationToken).ConfigureAwait(false);
            }

            if (invocation.CertificatesOption is not null || invocation.CertificatesVariable is not null)
            {
                certificatesPath = await WriteRootCertificatesAsync(cancellationToken).ConfigureAwait(false);
                if (invocation.CertificatesVariable is { } certificates)
                {
                    environment[certificates] = certificatesPath;
                }
            }

            // Right after the options file, which must come first, and before the database name, the last argument of some programs.
            if (invocation.CertificatesOption is { } option)
            {
                arguments.Insert(0, option + certificatesPath);
            }

            // MySQL takes the options file only as the first argument.
            if (secretPath is not null)
            {
                arguments.Insert(0, (invocation.SecretFile == ToolSecretFile.MySqlOptions ? "--defaults-extra-file=" : "--config=") + secretPath);
            }

            // Opened before the program starts: a file that cannot be read must not leave it waiting for an input that never comes.
            await using var input = invocation.InputFile is { } inputFile ? File.OpenRead(inputFile) : null;
            ProcessOutcome outcome;
            try
            {
                outcome = await BoundedProcess.RunAsync(
                    new ProcessRequest
                    {
                        Executable = executable,
                        Arguments = arguments,
                        Environment = environment,
                        RemoveVariable = key => InheritedPrefixes.Any(p => key.StartsWith(p, StringComparison.OrdinalIgnoreCase)),
                        Input = input,
                        ErrorTailLength = ErrorTailLength,
                    },
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Win32Exception)
            {
                return new Error("backup.tool_failed_to_start", "The backup program could not be started.", ErrorCategory.Dependency);
            }
            catch (OperationCanceledException)
            {
                return Result<ToolRunOutcome>.Cancelled();
            }

            var tail = password.IsEmpty ? outcome.ErrorTail : outcome.ErrorTail.Replace(new string(password.Span), "***", StringComparison.Ordinal);
            return new ToolRunOutcome(outcome.ExitCode, tail.Trim());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Error("backup.tool_io_failed", "A file of the backup could not be read or written.", ErrorCategory.Dependency);
        }
        finally
        {
            if (secretPath is not null)
            {
                TryDelete(secretPath);
            }

            if (certificatesPath is not null)
            {
                TryDelete(certificatesPath);
            }
        }
    }

    // Only the roots are trust anchors; the ones the system distrusts stay out.
    private async Task<string> WriteRootCertificatesAsync(CancellationToken cancellationToken)
    {
        var roots = new Dictionary<string, string>(StringComparer.Ordinal);
        var distrusted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var location in new[] { StoreLocation.LocalMachine, StoreLocation.CurrentUser })
        {
            foreach (var (name, add) in new (StoreName, Action<X509Certificate2>)[]
            {
                (StoreName.Disallowed, c => distrusted.Add(c.Thumbprint)),
                (StoreName.Root, c => roots[c.Thumbprint] = c.ExportCertificatePem()),
                (StoreName.AuthRoot, c => roots[c.Thumbprint] = c.ExportCertificatePem()),
            })
            {
                try
                {
                    using var store = new X509Store(name, location);
                    store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                    foreach (var certificate in store.Certificates)
                    {
                        add(certificate);
                        certificate.Dispose();
                    }
                }
                catch (CryptographicException)
                {
                    // A store that does not exist on this system adds nothing.
                }
            }
        }

        CreatePrivateFolder();
        var path = Path.Combine(temporaryDirectory, "roots-" + Guid.NewGuid().ToString("N") + ".pem");
        await File.WriteAllTextAsync(path, string.Join('\n', roots.Where(r => !distrusted.Contains(r.Key)).Select(r => r.Value)) + "\n", cancellationToken)
            .ConfigureAwait(false);
        return path;
    }

    private void CreatePrivateFolder()
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(temporaryDirectory); // Under the user's profile, which only the user reads.
        }
        else
        {
            Directory.CreateDirectory(temporaryDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private async Task<string> WriteSecretFileAsync(ToolSecretFile kind, ReadOnlyMemory<char> password, CancellationToken cancellationToken)
    {
        CreatePrivateFolder();
        var path = Path.Combine(temporaryDirectory, Guid.NewGuid().ToString("N") + ".tmp");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var value = new string(password.Span);
        var content = kind == ToolSecretFile.MySqlOptions
            ? "[client]\npassword=\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)
                .Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal) + "\"\n"
            : "password: '" + value.Replace("'", "''", StringComparison.Ordinal) + "'\n";
        try
        {
            await using var stream = new FileStream(path, options);
            await stream.WriteAsync(Encoding.UTF8.GetBytes(content), cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // The caller only removes a file it knows about.
            TryDelete(path);
            throw;
        }

        return path;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing else to do; the folder is private to the user.
        }
    }
}

/// <summary>Registration of the runner of external programs.</summary>
public static class ExternalToolsServiceCollectionExtensions
{
    /// <summary>
    /// Adds the runner and the installer; secret files go under <paramref name="temporaryDirectory"/> and are removed after each run,
    /// and downloaded programs stay under <paramref name="toolsDirectory"/>.
    /// </summary>
    public static IServiceCollection AddMdaExternalTools(this IServiceCollection services, string temporaryDirectory, string toolsDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(temporaryDirectory);
        ArgumentException.ThrowIfNullOrEmpty(toolsDirectory);
        services.AddSingleton<IToolPackageInstaller>(_ => new ToolPackageInstaller(
            toolsDirectory, OperatingSystem.IsWindows() ? ToolCatalog.Windows : [], new SocketsHttpHandler { AllowAutoRedirect = false }));
        return services.AddSingleton<IExternalToolRunner>(new ExternalToolRunner(temporaryDirectory, toolsDirectory));
    }
}
