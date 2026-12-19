using System.ComponentModel;
using System.Diagnostics;

namespace MyDataAdministrator.Infrastructure.Security.Linux;

/// <summary>Result of one <c>secret-tool</c> run.</summary>
/// <param name="ExecutableMissing">The executable was not found.</param>
/// <param name="ExitCode">Process exit code.</param>
/// <param name="StandardOutput">Standard output (holds the secret after a lookup).</param>
/// <param name="StandardError">Standard error.</param>
internal sealed record SecretToolOutcome(bool ExecutableMissing, int ExitCode, string StandardOutput, string StandardError)
{
    public static SecretToolOutcome Missing { get; } = new(true, -1, string.Empty, string.Empty);
}

/// <summary>Runs <c>secret-tool</c>. Seam for tests.</summary>
internal interface ISecretToolRunner
{
    /// <summary>Runs the tool with <paramref name="arguments"/>, writing <paramref name="standardInput"/> to its stdin.</summary>
    Task<SecretToolOutcome> RunAsync(
        IReadOnlyList<string> arguments,
        ReadOnlyMemory<char> standardInput,
        CancellationToken cancellationToken);
}

/// <summary>
/// Starts <c>secret-tool</c> directly (no shell). Arguments go through
/// <see cref="ProcessStartInfo.ArgumentList"/> and never contain the secret, which travels on stdin.
/// </summary>
internal sealed class SecretToolRunner : ISecretToolRunner
{
    public const string Executable = "secret-tool";

    public async Task<SecretToolOutcome> RunAsync(
        IReadOnlyList<string> arguments,
        ReadOnlyMemory<char> standardInput,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(Executable)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception)
        {
            return SecretToolOutcome.Missing;
        }

        try
        {
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.StandardInput.WriteAsync(standardInput, cancellationToken).ConfigureAwait(false);
            process.StandardInput.Close();
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return new SecretToolOutcome(false, process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }
}
