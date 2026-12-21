using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace Poc02;

/// <summary>Resultado de uma consulta pelo host: linhas recebidas e, se falhou, um código tipado.</summary>
internal sealed record QueryOutcome(long Rows, string? ErrorCode, TimeSpan Elapsed);

/// <summary>Lado do pai: inicia o host, fala com ele e transforma qualquer falha em erro tipado.</summary>
internal sealed class HostClient : IDisposable
{
    private readonly Process _process;
    private readonly NamedPipeClientStream _pipe;
    private readonly StringBuilder _output = new();

    private HostClient(Process process, NamedPipeClientStream pipe)
    {
        _process = process;
        _pipe = pipe;
    }

    public int Pid => _process.Id;

    public bool HasExited => _process.HasExited;

    public int ExitCode => _process.ExitCode;

    public string CapturedOutput => _output.ToString();

    public long HostWorkingSet()
    {
        _process.Refresh();
        return _process.WorkingSet64;
    }

    public long HostPeakWorkingSet()
    {
        _process.Refresh();
        return _process.PeakWorkingSet64;
    }

    public static async Task<HostClient> StartAsync()
    {
        var pipeName = "mda-poc-" + Guid.NewGuid().ToString("N");
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var start = Environment.ProcessPath!;
        var info = new ProcessStartInfo(start)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        if (Path.GetFileNameWithoutExtension(start).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            info.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        }

        info.ArgumentList.Add("--host");
        info.ArgumentList.Add(pipeName); // o nome do canal não é segredo; o token vai pelo stdin

        var process = Process.Start(info)!;
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var client = new HostClient(process, pipe);
        process.OutputDataReceived += (_, e) => client._output.AppendLine(e.Data);
        process.ErrorDataReceived += (_, e) => client._output.AppendLine(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.StandardInput.WriteLineAsync(token).ConfigureAwait(false);
        await process.StandardInput.FlushAsync().ConfigureAwait(false);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await pipe.ConnectAsync(timeout.Token).ConfigureAwait(false);
        await Msg.WriteAsync(pipe, Msg.Build(Msg.Hello, w => w.Write(token)), timeout.Token).ConfigureAwait(false);
        var ok = await Msg.ReadAsync(pipe, timeout.Token).ConfigureAwait(false);
        if (ok is null || ok[0] != Msg.HelloOk)
        {
            client.Dispose();
            throw new InvalidOperationException("host.handshake");
        }

        return client;
    }

    public async Task OpenAsync(string secret)
    {
        await Msg.WriteAsync(_pipe, Msg.Build(Msg.Open, w => w.Write(secret)), CancellationToken.None).ConfigureAwait(false);
        var ok = await Msg.ReadAsync(_pipe, CancellationToken.None).ConfigureAwait(false);
        if (ok is null || ok[0] != Msg.OpenOk)
        {
            throw new InvalidOperationException("host.open");
        }
    }

    public async Task<TimeSpan> PingAsync()
    {
        var t = Stopwatch.GetTimestamp();
        await Msg.WriteAsync(_pipe, Msg.Build(Msg.Ping, w => w.Write(t)), CancellationToken.None).ConfigureAwait(false);
        await Msg.ReadAsync(_pipe, CancellationToken.None).ConfigureAwait(false);
        return Stopwatch.GetElapsedTime(t);
    }

    public Task SendAsync(byte kind) => Msg.WriteAsync(_pipe, Msg.Build(kind), CancellationToken.None);

    /// <summary>Executa e consome o fluxo; sem quadro por <paramref name="idle"/> o host é morto (travado).</summary>
    public async Task<QueryOutcome> QueryAsync(string sql, TimeSpan idle, CancellationToken userCancel = default)
    {
        var started = Stopwatch.GetTimestamp();
        using var grace = new CancellationTokenSource();
        var graceExpired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var graceRegistration = grace.Token.Register(() => graceExpired.TrySetResult());
        using var cancelRegistration = userCancel.Register(() =>
        {
            _ = Msg.WriteAsync(_pipe, Msg.Build(Msg.Cancel), CancellationToken.None);
            grace.CancelAfter(TimeSpan.FromSeconds(3)); // o host tem 3 s para obedecer; depois é morto
        });

        try
        {
            var write = Msg.WriteAsync(_pipe, Msg.Build(Msg.Query, w => w.Write(sql)), CancellationToken.None);
            if (await Task.WhenAny(write, Task.Delay(idle)).ConfigureAwait(false) != write)
            {
                Kill(); // nem a escrita é cancelável: o prazo vale para ela também
                return new QueryOutcome(0, "host.unresponsive", Stopwatch.GetElapsedTime(started));
            }

            await write.ConfigureAwait(false);
            long rows = 0;
            while (true)
            {
                // A leitura do canal não é cancelável de forma confiável (no Windows ela continua pendente): corre contra um
                // relógio e, vencido o prazo, o host é morto, o que quebra o canal e libera a leitura.
                var read = Msg.ReadAsync(_pipe, CancellationToken.None);
                var winner = await Task.WhenAny(read, Task.Delay(idle), graceExpired.Task).ConfigureAwait(false);
                if (winner != read)
                {
                    Kill();
                    try
                    {
                        await read.ConfigureAwait(false);
                    }
                    catch (IOException)
                    {
                    }

                    return new QueryOutcome(rows, graceExpired.Task.IsCompleted ? "host.cancel_timeout" : "host.unresponsive", Stopwatch.GetElapsedTime(started));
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

                if (frame is null)
                {
                    _process.WaitForExit(2000);
                    return new QueryOutcome(rows, "host.crashed", Stopwatch.GetElapsedTime(started));
                }

                switch (frame[0])
                {
                    case Msg.Rows:
                        rows += BitConverter.ToInt32(frame, 1);
                        break;
                    case Msg.Done:
                        return new QueryOutcome(rows, null, Stopwatch.GetElapsedTime(started));
                    case Msg.Error:
                        var r = new BinaryReader(new MemoryStream(frame, 1, frame.Length - 1));
                        return new QueryOutcome(rows, r.ReadString(), Stopwatch.GetElapsedTime(started));
                }
            }
        }
        catch (IOException)
        {
            _process.WaitForExit(2000);
            return new QueryOutcome(0, "host.crashed", Stopwatch.GetElapsedTime(started));
        }
    }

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

    public void Dispose()
    {
        Kill();
        _pipe.Dispose();
        _process.Dispose();
    }
}
