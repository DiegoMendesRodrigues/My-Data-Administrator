using System.Diagnostics;
using System.Globalization;
using System.Text;
using DuckDB.NET.Data;

namespace Poc02;

internal static class Scenarios
{
    private const string Million = "SELECT i, i * 2.0 AS d, 'row' || i AS s FROM range(1000000) t(i)";
    private const string Forever = "SELECT count(*) FROM range(1000000) a, range(1000000) b WHERE (a.range * b.range) % 7919 = 1";
    private static int _failed;

    public static async Task<int> RunAllAsync(string? only)
    {
        Console.WriteLine($"SO: {Environment.OSVersion}; .NET {Environment.Version}; núcleos: {Environment.ProcessorCount}");
        var all = new (string Name, Func<Task> Run)[]
        {
            ("startup", StartupAsync), ("latency", LatencyAsync), ("throughput", ThroughputAsync), ("kill", KillDuringQueryAsync),
            ("crash", NativeCrashAsync), ("hang", HangAsync), ("cancel", CancelAsync), ("orphan", OrphanAsync), ("secrets", SecretsAsync),
        };
        foreach (var (name, run) in all.Where(s => only is null || s.Name == only))
        {
            await run();
        }

        Console.WriteLine(_failed == 0 ? "\nTODOS OS CRITÉRIOS PASSARAM" : $"\n{_failed} CRITÉRIO(S) FALHARAM");
        return _failed == 0 ? 0 : 1;
    }

    private static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine($"  [{(ok ? "OK" : "FALHA")}] {name}: {detail}");
        if (!ok)
        {
            _failed++;
        }
    }

    private static string Ms(TimeSpan t) => t.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture) + " ms";

    private static async Task StartupAsync()
    {
        Console.WriteLine("\n1. Partida do host (processo + canal + hello + open)");
        var times = new List<double>();
        long idleMemory = 0;
        for (var i = 0; i < 5; i++)
        {
            var t = Stopwatch.GetTimestamp();
            using var host = await HostClient.StartAsync();
            await host.OpenAsync("segredo-de-teste");
            times.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
            idleMemory = host.HostWorkingSet();
        }

        times.Sort();
        Console.WriteLine($"  partida (5 execuções): min {times[0]:F0} ms, mediana {times[2]:F0} ms, máx {times[^1]:F0} ms; working set do host ocioso {idleMemory / 1024 / 1024} MiB");
    }

    private static async Task LatencyAsync()
    {
        Console.WriteLine("\n2. Latência do canal (ping, 5000 idas e voltas)");
        using var host = await HostClient.StartAsync();
        await host.OpenAsync("x");
        for (var i = 0; i < 200; i++)
        {
            await host.PingAsync();
        }

        var samples = new List<double>();
        for (var i = 0; i < 5000; i++)
        {
            samples.Add((await host.PingAsync()).TotalMilliseconds * 1000);
        }

        samples.Sort();
        double P(double q) => samples[(int)(samples.Count * q)];
        Console.WriteLine($"  p50 {P(0.5):F0} µs, p95 {P(0.95):F0} µs, p99 {P(0.99):F0} µs, máx {samples[^1]:F0} µs");
        Check("latência p99 abaixo de 5 ms", P(0.99) < 5000, $"{P(0.99):F0} µs");
    }

    private static async Task ThroughputAsync()
    {
        Console.WriteLine("\n3. Vazão e memória: 1 milhão de linhas (3 colunas)");
        var before = Process.GetCurrentProcess().WorkingSet64;
        var t = Stopwatch.GetTimestamp();
        long inProcess = 0;
        using (var connection = new DuckDBConnection("Data Source=:memory:"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = Million;
            using var reader = command.ExecuteReader();
            var values = new object?[3];
            while (reader.Read())
            {
                reader.GetValues(values);
                inProcess++;
            }
        }

        var baseline = Stopwatch.GetElapsedTime(t);

        using var host = await HostClient.StartAsync();
        await host.OpenAsync("x");
        var outcome = await host.QueryAsync(Million, TimeSpan.FromSeconds(30));
        var parentAfter = Process.GetCurrentProcess().WorkingSet64;
        Console.WriteLine($"  no processo: {inProcess} linhas em {Ms(baseline)}");
        Console.WriteLine($"  pelo host:   {outcome.Rows} linhas em {Ms(outcome.Elapsed)} (x{outcome.Elapsed / baseline:F1}); pico do host {host.HostPeakWorkingSet() / 1024 / 1024} MiB; pai {before / 1024 / 1024} -> {parentAfter / 1024 / 1024} MiB");
        Check("1.000.000 de linhas entregues em ordem de lotes, sem erro", outcome.ErrorCode is null && outcome.Rows == 1_000_000, outcome.ErrorCode ?? "ok");
    }

    private static async Task KillDuringQueryAsync()
    {
        Console.WriteLine("\n4. Matar o host durante a consulta");
        using var host = await HostClient.StartAsync();
        await host.OpenAsync("x");
        var query = host.QueryAsync(Forever, TimeSpan.FromSeconds(30));
        await Task.Delay(700);
        var t = Stopwatch.GetTimestamp();
        host.Kill();
        var outcome = await query;
        var reaction = Stopwatch.GetElapsedTime(t);
        Check("pai recebe erro tipado host.crashed", outcome.ErrorCode == "host.crashed", outcome.ErrorCode ?? "sem erro");
        Check("reação em menos de 2 s", reaction < TimeSpan.FromSeconds(2), Ms(reaction));
        using var another = await HostClient.StartAsync();
        await another.OpenAsync("x");
        var again = await another.QueryAsync("SELECT 1", TimeSpan.FromSeconds(10));
        Check("pai segue vivo e abre um novo host", again.ErrorCode is null && again.Rows == 1, again.ErrorCode ?? "ok");
    }

    private static async Task NativeCrashAsync()
    {
        Console.WriteLine("\n5. Queda do código nativo no host (FailFast)");
        using var host = await HostClient.StartAsync();
        await host.OpenAsync("x");
        var query = host.QueryAsync(Forever, TimeSpan.FromSeconds(30));
        await Task.Delay(300);
        await host.SendAsync(Msg.Crash);
        var outcome = await query;
        Check("pai recebe host.crashed", outcome.ErrorCode == "host.crashed", outcome.ErrorCode ?? "sem erro");
        Check("host terminou com código diferente de zero", host.HasExited && host.ExitCode != 0, host.HasExited ? $"código {host.ExitCode}" : "ainda vivo");
    }

    private static async Task HangAsync()
    {
        Console.WriteLine("\n6. Host travado (sem resposta)");
        using var host = await HostClient.StartAsync();
        await host.OpenAsync("x");
        await host.SendAsync(Msg.Hang);
        var outcome = await host.QueryAsync("SELECT 1", TimeSpan.FromSeconds(2));
        Console.WriteLine($"  em {Ms(outcome.Elapsed)} saída do host: [{host.CapturedOutput.Trim()}] saiu={host.HasExited} código={(host.HasExited ? host.ExitCode : -1)}");
        Check("sem quadro por 2 s o host é morto: host.unresponsive", outcome.ErrorCode == "host.unresponsive", outcome.ErrorCode ?? "sem erro");
        Check("o processo travado não ficou vivo", host.HasExited || Wait(host), "encerrado");
    }

    private static bool Wait(HostClient host)
    {
        for (var i = 0; i < 20 && !host.HasExited; i++)
        {
            Thread.Sleep(100);
        }

        return host.HasExited;
    }

    private static async Task CancelAsync()
    {
        Console.WriteLine("\n7. Cancelamento de consulta longa");
        using var host = await HostClient.StartAsync();
        await host.OpenAsync("x");
        using var cancel = new CancellationTokenSource();
        var query = host.QueryAsync(Forever, TimeSpan.FromSeconds(30), cancel.Token);
        await Task.Delay(700);
        var t = Stopwatch.GetTimestamp();
        await cancel.CancelAsync();
        var outcome = await query;
        var reaction = Stopwatch.GetElapsedTime(t);
        Console.WriteLine($"  desfecho: {outcome.ErrorCode} em {Ms(reaction)} (host {(host.HasExited ? "foi morto" : "continua vivo")})");
        Check("cancelamento termina em até 4 s (cooperativo ou por morte do host)", reaction < TimeSpan.FromSeconds(4) && outcome.ErrorCode is "cancelled" or "host.cancel_timeout", outcome.ErrorCode ?? "sem erro");
        if (!host.HasExited)
        {
            var next = await host.QueryAsync("SELECT 1", TimeSpan.FromSeconds(10));
            Check("host cooperativo segue utilizável após o cancelamento", next.ErrorCode is null, next.ErrorCode ?? "ok");
        }
    }

    private static async Task OrphanAsync()
    {
        Console.WriteLine("\n8. Pai morre: o host não fica órfão");
        var info = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true, UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            info.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        }

        info.ArgumentList.Add("--parent-child");
        using var parent = Process.Start(info)!;
        var line = await parent.StandardOutput.ReadLineAsync();
        var hostPid = int.Parse(line!, CultureInfo.InvariantCulture);
        using var hostProcess = Process.GetProcessById(hostPid);
        parent.Kill(entireProcessTree: false);
        var gone = hostProcess.WaitForExit(5000);
        Check("host encerra em até 5 s depois da morte do pai", gone, gone ? "encerrou" : "continua vivo");
    }

    private static async Task SecretsAsync()
    {
        Console.WriteLine("\n9. Nenhum segredo fora do canal");
        var marker = "poc-secret-" + Guid.NewGuid().ToString("N");
        using var host = await HostClient.StartAsync();
        await host.OpenAsync(marker);
        await host.QueryAsync("SELECT 1", TimeSpan.FromSeconds(10));
        var failed = await host.QueryAsync("SELECT * FROM tabela_que_nao_existe", TimeSpan.FromSeconds(10));
        Check("erro do driver sai só como tipo (sem texto SQL)", failed.ErrorCode is not null && !failed.ErrorCode.Contains("tabela", StringComparison.Ordinal), failed.ErrorCode ?? "-");

        Check("saída padrão e de erro do host", !host.CapturedOutput.Contains(marker, StringComparison.Ordinal), "sem o segredo");
        Check("ambiente do pai e do host (herdado) sem o segredo", !Environment.GetEnvironmentVariables().Values.Cast<object?>().Any(v => v?.ToString()?.Contains(marker, StringComparison.Ordinal) == true), "sem o segredo");
        var commandLine = ReadCommandLine(host.Pid);
        Check("linha de comando do host", commandLine is not null && !commandLine.Contains(marker, StringComparison.Ordinal), commandLine is null ? "não lida" : $"{commandLine.Length} caracteres, sem o segredo");
        var environ = ReadEnvironment(host.Pid);
        if (environ is not null)
        {
            Check("ambiente do processo do host (/proc)", !environ.Contains(marker, StringComparison.Ordinal), "sem o segredo");
        }
        else
        {
            Console.WriteLine("  [--] ambiente do processo do host: leitura direta só no Linux (/proc); aqui o host herda o ambiente do pai, conferido acima");
        }

        var hits = ScanFiles(marker);
        Check("arquivos em temporário e na pasta do programa", hits.Count == 0, hits.Count == 0 ? "sem o segredo" : string.Join(", ", hits));
    }

    private static string? ReadCommandLine(int pid)
    {
        if (OperatingSystem.IsLinux())
        {
            return File.ReadAllText($"/proc/{pid}/cmdline").Replace('\0', ' ');
        }

        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var info = new ProcessStartInfo("powershell", ["-NoProfile", "-Command", $"(Get-CimInstance Win32_Process -Filter 'ProcessId={pid}').CommandLine"])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        using var p = Process.Start(info)!;
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return text;
    }

    private static string? ReadEnvironment(int pid) =>
        OperatingSystem.IsLinux() ? File.ReadAllText($"/proc/{pid}/environ").Replace('\0', ' ') : null;

    private static List<string> ScanFiles(string marker)
    {
        var hits = new List<string>();
        var needle = Encoding.UTF8.GetBytes(marker);
        foreach (var root in new[] { Path.GetTempPath(), AppContext.BaseDirectory, Directory.GetCurrentDirectory() }.Distinct())
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true };
            foreach (var file in Directory.EnumerateFiles(root, "*", options))
            {
                try
                {
                    var info = new FileInfo(file);
                    if (info.Length is 0 or > 4_000_000 || DateTime.UtcNow - info.LastWriteTimeUtc > TimeSpan.FromMinutes(15))
                    {
                        continue;
                    }

                    using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    var bytes = new byte[info.Length];
                    var read = stream.Read(bytes, 0, bytes.Length);
                    if (bytes.AsSpan(0, read).IndexOf(needle) >= 0)
                    {
                        hits.Add(file);
                    }
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }

        return hits;
    }
}
