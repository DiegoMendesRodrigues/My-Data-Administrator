using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;

namespace MyDataAdministrator.Connectors.Isolation;

/// <summary>The parent side of one helper process and its channel. One request at a time; cancel may arrive from another thread.</summary>
internal sealed class HostProcess : IAsyncDisposable
{
    private readonly Process _process;
    private readonly NamedPipeClientStream _pipe;
    private readonly HostLaunchOptions _options;
    private readonly SemaphoreSlim _write = new(1, 1);
    private TaskCompletionSource? _graceExpired;

    private HostProcess(Process process, NamedPipeClientStream pipe, HostLaunchOptions options)
    {
        _process = process;
        _pipe = pipe;
        _options = options;
    }

    public bool HasExited => _process.HasExited;

    public int Pid => _process.Id;

    public static async Task<HostProcess> StartAsync(HostLaunchOptions options, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.VerifyIntegrity() is { } problem)
        {
            throw new RemoteDbException(RemoteFailureKind.HostStartFailed, problem);
        }

        var pipeName = "mda-host-" + Guid.NewGuid().ToString("N");
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var info = new ProcessStartInfo(options.HostPath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        info.Environment["DOTNET_GCHeapHardLimit"] = Convert.ToString(Math.Max(64, options.MaxManagedMemoryMiB) * 1024L * 1024L, 16);

        // Only a name and a folder go on the command line and in the environment; the token goes by standard input.
        info.ArgumentList.Add("--pipe");
        info.ArgumentList.Add(pipeName);
        if (!string.IsNullOrWhiteSpace(options.NativeLibraryDirectory))
        {
            AddToSearchPath(info, options.NativeLibraryDirectory);

            // Where the helper looks for the managed provider of the IBM client the user installed (ADR-MDA-040).
            info.Environment["MDA_CLIENT_DIR"] = options.NativeLibraryDirectory;
        }

        Process process;
        try
        {
            process = Process.Start(info) ?? throw new InvalidOperationException("The helper did not start.");
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            throw new RemoteDbException(RemoteFailureKind.HostStartFailed, "The connector helper could not be started.");
        }

        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var host = new HostProcess(process, pipe, options);

        // Nothing the host prints is kept: it never receives secrets, and its output is not a log.
        process.OutputDataReceived += static (_, _) => { };
        process.ErrorDataReceived += static (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.StandardInput.WriteLineAsync(token.AsMemory(), ct).ConfigureAwait(false);
            await process.StandardInput.FlushAsync(ct).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            await pipe.ConnectAsync(timeout.Token).ConfigureAwait(false);
            await host.SendAsync(Wire.Build(Wire.Hello, w => { w.Write(token); w.Write(Wire.ProtocolVersion); })).ConfigureAwait(false);
            var ok = await host.ReceiveAsync().ConfigureAwait(false);
            if (ok[0] != Wire.HelloOk)
            {
                throw new RemoteDbException(RemoteFailureKind.HostStartFailed, "The connector helper refused the handshake.");
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or TimeoutException)
        {
            await host.DisposeAsync().ConfigureAwait(false);
            throw new RemoteDbException(RemoteFailureKind.HostStartFailed, "The connector helper did not answer the handshake.");
        }
        catch
        {
            await host.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        return host;
    }

    public async Task SendAsync(byte[] payload)
    {
        await _write.WaitAsync().ConfigureAwait(false);
        try
        {
            var write = Wire.WriteAsync(_pipe, payload, CancellationToken.None);

            // Writes cannot be cancelled by token: a host that never reads is detected by the clock and killed.
            using var clock = new CancellationTokenSource();
            var winner = await Task.WhenAny(write, Task.Delay(_options.Idle, clock.Token)).ConfigureAwait(false);
            await clock.CancelAsync().ConfigureAwait(false);
            if (winner != write)
            {
                Kill();
                throw new RemoteDbException(RemoteFailureKind.HostUnresponsive, "The connector helper stopped answering.");
            }

            await write.ConfigureAwait(false);
        }
        catch (IOException)
        {
            throw Crashed();
        }
        finally
        {
            _write.Release();
        }
    }

    /// <summary>Next frame that is not a heartbeat. Heartbeats reset the idle clock; silence kills the host.</summary>
    public async Task<byte[]> ReceiveAsync()
    {
        while (true)
        {
            var read = Wire.ReadAsync(_pipe, CancellationToken.None);

            // The clock stops with the frame: a result set of many frames must not leave one pending timer for each.
            using var clock = new CancellationTokenSource();
            var idle = Task.Delay(_options.Idle, clock.Token);
            var grace = _graceExpired?.Task;
            var winner = await (grace is null ? Task.WhenAny(read, idle) : Task.WhenAny(read, idle, grace)).ConfigureAwait(false);
            await clock.CancelAsync().ConfigureAwait(false);
            if (winner != read)
            {
                var cancelling = grace is { IsCompleted: true };
                Kill();
                try
                {
                    await read.ConfigureAwait(false);
                }
                catch (IOException)
                {
                }

                throw cancelling
                    ? new RemoteDbException(RemoteFailureKind.CancelTimeout, "The connector helper did not stop on cancellation and was ended.")
                    : new RemoteDbException(RemoteFailureKind.HostUnresponsive, "The connector helper stopped answering and was ended.");
            }

            byte[]? frame;
            try
            {
                frame = await read.ConfigureAwait(false);
            }
            catch (IOException)
            {
                frame = null;
            }
            catch (InvalidDataException)
            {
                Kill();
                throw new RemoteDbException(RemoteFailureKind.Protocol, "The connector helper sent an invalid message.");
            }

            if (frame is null)
            {
                throw Crashed();
            }

            if (frame[0] == Wire.Heartbeat)
            {
                continue;
            }

            return frame;
        }
    }

    /// <summary>Asks the host to cancel the request in flight; if it does not finish within the grace period it is killed.</summary>
    public void RequestCancel()
    {
        if (_graceExpired is not null || _process.HasExited)
        {
            return;
        }

        var tcs = _graceExpired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Task.Delay(_options.Grace).ContinueWith(_ => tcs.TrySetResult(), TaskScheduler.Default);
        _ = SendAsync(Wire.Build(Wire.Cancel)).ContinueWith(static t => _ = t.Exception, TaskScheduler.Default);
    }

    /// <summary>Called when a request ended (any terminal frame): the cancellation clock stops.</summary>
    public void RequestEnded() => _graceExpired = null;

    public void Kill()
    {
        try
        {
            _process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        Kill();
        await _pipe.DisposeAsync().ConfigureAwait(false);
        _process.Dispose();
        _write.Dispose();
    }

    private RemoteDbException Crashed()
    {
        _process.WaitForExit(2000);
        return new RemoteDbException(RemoteFailureKind.HostCrashed, "The connector helper ended unexpectedly.");
    }

    private static void AddToSearchPath(ProcessStartInfo info, string directory)
    {
        var full = Path.GetFullPath(directory);
        var separator = Path.PathSeparator;
        var name = OperatingSystem.IsWindows() ? "PATH" : "LD_LIBRARY_PATH";
        var current = info.Environment.TryGetValue(name, out var value) ? value : Environment.GetEnvironmentVariable(name);
        info.Environment[name] = string.IsNullOrEmpty(current) ? full : full + separator + current;
    }
}
