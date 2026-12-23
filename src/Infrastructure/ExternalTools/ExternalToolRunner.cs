using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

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

    internal static string? Find(IReadOnlyList<string> tools, string? folder, string? searchPath, Func<string, bool> exists, bool windows)
    {
        // Only .exe on Windows: a .cmd or .bat goes through the command prompt, which reads the arguments again.
        var suffix = windows ? ".exe" : string.Empty;
        var folders = (searchPath ?? string.Empty).Split(windows ? ';' : ':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (!string.IsNullOrWhiteSpace(folder))
        {
            folders.Insert(0, folder.Trim());
        }

        var absolute = folders.Where(f => windows ? f.Length > 2 && f[1] == ':' : f.Length > 0 && f[0] == '/').ToArray();
        return (from candidate in absolute
                from tool in tools
                let path = candidate.TrimEnd('/', '\\') + (windows ? "\\" : "/") + tool + suffix
                where exists(path)
                select path).FirstOrDefault();
    }

    public async Task<Result<ToolRunOutcome>> RunAsync(
        string executable, ToolInvocation invocation, ReadOnlyMemory<char> password, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(executable);
        ArgumentNullException.ThrowIfNull(invocation);
        string? secretPath = null;
        string? certificatesPath = null;
        try
        {
            var startInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8,
                CreateNoWindow = true,
            };
            foreach (var key in startInfo.Environment.Keys.ToArray())
            {
                if (InheritedPrefixes.Any(p => key.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                {
                    startInfo.Environment.Remove(key);
                }
            }

            foreach (var (key, value) in invocation.Environment)
            {
                startInfo.Environment[key] = value;
            }

            if (invocation.PasswordVariable is { } variable && !password.IsEmpty)
            {
                startInfo.Environment[variable] = new string(password.Span);
            }

            if (invocation.SecretFile != ToolSecretFile.None && !password.IsEmpty)
            {
                secretPath = await WriteSecretFileAsync(invocation.SecretFile, password, cancellationToken).ConfigureAwait(false);

                // MySQL takes the options file only as the first argument.
                startInfo.ArgumentList.Add(invocation.SecretFile == ToolSecretFile.MySqlOptions
                    ? "--defaults-extra-file=" + secretPath
                    : "--config=" + secretPath);
            }

            if (invocation.CertificatesOption is not null || invocation.CertificatesVariable is not null)
            {
                certificatesPath = await WriteRootCertificatesAsync(cancellationToken).ConfigureAwait(false);
                if (invocation.CertificatesVariable is { } certificates)
                {
                    startInfo.Environment[certificates] = certificatesPath;
                }
            }

            foreach (var argument in invocation.Arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            // Right after the options file, which must come first, and before the database name, the last argument of some programs.
            if (invocation.CertificatesOption is { } option)
            {
                var at = startInfo.ArgumentList.Count - invocation.Arguments.Count;
                startInfo.ArgumentList.Insert(at, option + certificatesPath);
            }

            // Opened before the program starts: a file that cannot be read must not leave it waiting for an input that never comes.
            await using var input = invocation.InputFile is { } inputFile ? File.OpenRead(inputFile) : null;
            using var process = new Process { StartInfo = startInfo };
            try
            {
                process.Start();
            }
            catch (Win32Exception)
            {
                return new Error("backup.tool_failed_to_start", "The backup program could not be started.", ErrorCategory.Dependency);
            }

            try
            {
                var output = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, cancellationToken);
                var error = ReadTailAsync(process.StandardError, cancellationToken);
                await SendInputAsync(process, input, cancellationToken).ConfigureAwait(false);
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                await output.ConfigureAwait(false);
                var tail = await error.ConfigureAwait(false);
                if (!password.IsEmpty)
                {
                    tail = tail.Replace(new string(password.Span), "***", StringComparison.Ordinal);
                }

                return new ToolRunOutcome(process.ExitCode, tail.Trim());
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                return Result<ToolRunOutcome>.Cancelled();
            }
            catch
            {
                // Whatever went wrong here, the program (which knows the password) does not outlive the call.
                process.Kill(entireProcessTree: true);
                throw;
            }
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

    private static async Task SendInputAsync(Process process, FileStream? input, CancellationToken cancellationToken)
    {
        try
        {
            if (input is not null)
            {
                await input.CopyToAsync(process.StandardInput.BaseStream, cancellationToken).ConfigureAwait(false);
            }

            process.StandardInput.Close();
        }
        catch (IOException) when (input is not null)
        {
            // The program stopped reading; its exit code and error output say why.
        }
    }

    private static async Task<string> ReadTailAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var tail = new StringBuilder();
        var buffer = new char[1_024];
        int read;
        while ((read = await reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            tail.Append(buffer, 0, read);
            if (tail.Length > ErrorTailLength)
            {
                tail.Remove(0, tail.Length - ErrorTailLength);
            }
        }

        return tail.ToString();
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
