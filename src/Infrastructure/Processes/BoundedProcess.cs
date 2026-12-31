using System.Diagnostics;
using System.Text;

namespace MyDataAdministrator.Infrastructure.Processes;

/// <summary>A program to run: by full path, with a list of arguments and no shell.</summary>
public sealed record ProcessRequest
{
    /// <summary>Full path of the program.</summary>
    public required string Executable { get; init; }

    /// <summary>Arguments, one per entry; never joined into a command line.</summary>
    public required IReadOnlyList<string> Arguments { get; init; }

    /// <summary>Variables added to, or replacing, the inherited ones.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    /// <summary>Says which inherited variables the program must not receive.</summary>
    public Func<string, bool>? RemoveVariable { get; init; }

    /// <summary>What the program reads from its standard input; null closes it at once.</summary>
    public Stream? Input { get; init; }

    /// <summary>How many bytes of the standard output are kept; 0 discards all of it.</summary>
    public int OutputLimit { get; init; }

    /// <summary>Whether a program that writes more than <see cref="OutputLimit"/> is ended right away.</summary>
    public bool StopAtOutputLimit { get; init; }

    /// <summary>Reads the standard output as it arrives, piece by piece, instead of keeping it; <see cref="OutputLimit"/> is not used then.</summary>
    public Action<ReadOnlyMemory<byte>>? OutputPart { get; init; }

    /// <summary>How many characters of the end of the error output are kept.</summary>
    public int ErrorTailLength { get; init; } = 2_000;

    /// <summary>Called with each line of the error output as it arrives, on a thread pool thread.</summary>
    public Action<string>? ErrorLine { get; init; }
}

/// <summary>What a program produced.</summary>
public sealed record ProcessOutcome(int ExitCode, byte[] Output, bool OutputTruncated, string ErrorTail);

/// <summary>
/// Runs a program without a shell, with bounded output, and ends its whole process tree when cancelled or when something fails
/// (ADR-MDA-059 and ADR-MDA-086).
/// </summary>
public static class BoundedProcess
{
    /// <summary>
    /// Runs the program. Throws <see cref="System.ComponentModel.Win32Exception"/> when it cannot start and
    /// <see cref="OperationCanceledException"/> when cancelled, after ending the process.
    /// </summary>
    public static async Task<ProcessOutcome> RunAsync(ProcessRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var startInfo = new ProcessStartInfo(request.Executable)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        };
        if (request.RemoveVariable is { } remove)
        {
            foreach (var key in startInfo.Environment.Keys.ToArray())
            {
                if (remove(key))
                {
                    startInfo.Environment.Remove(key);
                }
            }
        }

        foreach (var (key, value) in request.Environment)
        {
            startInfo.Environment[key] = value;
        }

        foreach (var argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        cancellationToken.ThrowIfCancellationRequested();
        process.Start();
        try
        {
            var output = ReadOutputAsync(process, request, cancellationToken);
            var error = ReadErrorAsync(process.StandardError, request, cancellationToken);
            await SendInputAsync(process, request.Input, cancellationToken).ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            var (bytes, truncated) = await output.ConfigureAwait(false);
            var tail = await error.ConfigureAwait(false);
            return new ProcessOutcome(process.ExitCode, bytes, truncated, tail);
        }
        catch
        {
            // Cancelled or broken: the program, which may hold a password, does not outlive the call.
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
    }

    private static async Task<(byte[] Bytes, bool Truncated)> ReadOutputAsync(
        Process process, ProcessRequest request, CancellationToken cancellationToken)
    {
        var stream = process.StandardOutput.BaseStream;
        using var kept = new MemoryStream();
        var buffer = new byte[16 * 1024];
        var truncated = false;
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (request.OutputPart is { } part)
            {
                try
                {
                    part(buffer.AsMemory(0, read));
                }
                catch
                {
                    // Nobody reads the rest: the program would wait forever to write it.
                    process.Kill(entireProcessTree: true);
                    throw;
                }

                continue;
            }

            var room = request.OutputLimit - (int)kept.Length;
            kept.Write(buffer, 0, Math.Min(read, Math.Max(room, 0)));
            if (read > room && request.OutputLimit > 0)
            {
                truncated = true;
                if (request.StopAtOutputLimit)
                {
                    process.Kill(entireProcessTree: true);
                    break;
                }
            }
        }

        return (kept.ToArray(), truncated);
    }

    private static async Task SendInputAsync(Process process, Stream? input, CancellationToken cancellationToken)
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

    // Progress lines end in a carriage return: both breaks count, so each update is reported.
    private static async Task<string> ReadErrorAsync(StreamReader reader, ProcessRequest request, CancellationToken cancellationToken)
    {
        var tail = new StringBuilder();
        var line = new StringBuilder();
        var buffer = new char[1_024];
        int read;
        while ((read = await reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            tail.Append(buffer, 0, read);
            if (tail.Length > request.ErrorTailLength)
            {
                tail.Remove(0, tail.Length - request.ErrorTailLength);
            }

            if (request.ErrorLine is null)
            {
                continue;
            }

            foreach (var character in buffer.AsSpan(0, read))
            {
                if (character is '\r' or '\n')
                {
                    if (line.Length > 0)
                    {
                        request.ErrorLine(line.ToString());
                        line.Clear();
                    }
                }
                else if (line.Length < request.ErrorTailLength)
                {
                    line.Append(character);
                }
            }
        }

        return tail.ToString();
    }
}
