using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.IO.Pipes;
using MyDataAdministrator.Connectors.Isolation;

namespace MyDataAdministrator.IntegrationTests.Isolation;

/// <summary>The remote ADO.NET provider against a real helper process (ADR-MDA-004 and ADR-MDA-039), with SQLite as the driver.</summary>
public sealed class IsolationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HostLaunchOptions Launch(TimeSpan? idle = null, TimeSpan? grace = null) => new(
        Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Isolation.TestHost.exe" : "Isolation.TestHost"),
        RequireIntegrity: false,
        IdleTimeout: idle,
        CancelGrace: grace);

    private static async Task<RemoteDbConnection> OpenAsync(HostLaunchOptions? launch = null, string connectionString = "Data Source=:memory:")
    {
        var connection = new RemoteDbConnection(launch ?? Launch(), "sqlite") { ConnectionString = connectionString };
        await connection.OpenAsync(Ct);
        return connection;
    }

    private static async Task<object?> ScalarAsync(DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync(Ct);
    }

    private static async Task ExecuteAsync(DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Ct);
    }

    [Fact]
    public async Task Open_RunsTheDriverInAnotherProcess()
    {
        await using var connection = await OpenAsync();

        var hostPid = Convert.ToInt32(await ScalarAsync(connection, "SELECT test_pid()"), System.Globalization.CultureInfo.InvariantCulture);

        Assert.NotEqual(Environment.ProcessId, hostPid);
        Assert.Equal(hostPid, connection.HostProcessId);
        Assert.Equal(ConnectionState.Open, connection.State);
        Assert.False(string.IsNullOrEmpty(connection.ServerVersion));
    }

    [Fact]
    public async Task Reader_ReturnsColumnsTypesAndValues()
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 7 AS n, 'texto' AS s, 1.5 AS d, NULL AS z, x'0102' AS b";

        await using var reader = await command.ExecuteReaderAsync(Ct);

        Assert.True(reader.HasRows);
        Assert.Equal(5, reader.FieldCount);
        Assert.Equal(["n", "s", "d", "z", "b"], Enumerable.Range(0, 5).Select(reader.GetName));
        Assert.True(await reader.ReadAsync(Ct));
        Assert.Equal(7L, reader.GetInt64(0));
        Assert.Equal("texto", reader.GetString(1));
        Assert.Equal(1.5, reader.GetDouble(2));
        Assert.True(reader.IsDBNull(3));
        Assert.Equal(new byte[] { 1, 2 }, (byte[])reader.GetValue(4));
        Assert.False(await reader.ReadAsync(Ct));
        Assert.False(await reader.NextResultAsync(Ct));
    }

    [Fact]
    public async Task Reader_ClosedAfterTheLastRow_KeepsTheEndOfTheRequest_InsteadOfCancelling()
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE t (n INTEGER); INSERT INTO t (n) VALUES (1) RETURNING n";
        var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
        }

        await reader.CloseAsync();

        // The closing frame was read, not thrown away by the drain of a cancelled request.
        Assert.Equal(1, reader.RecordsAffected);
    }

    [Fact]
    public async Task Parameters_AreBoundNotConcatenated()
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT @a || @b, @n + 1, @missing IS NULL";
        AddParameter(command, "@a", "ma");
        AddParameter(command, "@b", "'; DROP TABLE x; --");
        AddParameter(command, "@n", 41L);
        AddParameter(command, "@missing", DBNull.Value);

        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));

        Assert.Equal("ma'; DROP TABLE x; --", reader.GetString(0));
        Assert.Equal(42L, reader.GetInt64(1));
        Assert.Equal(1L, reader.GetInt64(2));
    }

    [Fact]
    public async Task Transaction_CommitsAndRollsBack()
    {
        await using var connection = await OpenAsync();
        await ExecuteAsync(connection, "CREATE TABLE t (id INTEGER)");

        await using (var rolledBack = await connection.BeginTransactionAsync(Ct))
        {
            await ExecuteAsync(connection, "INSERT INTO t VALUES (1)");
            await rolledBack.RollbackAsync(Ct);
        }

        Assert.Equal(0L, await ScalarAsync(connection, "SELECT count(*) FROM t"));

        await using (var committed = await connection.BeginTransactionAsync(Ct))
        {
            await ExecuteAsync(connection, "INSERT INTO t VALUES (1), (2)");
            await committed.CommitAsync(Ct);
        }

        Assert.Equal(2L, await ScalarAsync(connection, "SELECT count(*) FROM t"));
    }

    [Fact]
    public async Task Reader_StreamsManyRows_AndStoppingEarlyLeavesTheConnectionUsable()
    {
        await using var connection = await OpenAsync();
        const string Many = "WITH RECURSIVE c(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM c WHERE i < 300000) SELECT i, 'linha ' || i FROM c";

        long count = 0;
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = Many;
            await using var reader = await command.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                count++;
            }
        }

        Assert.Equal(300_000, count);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = Many;
            await using var reader = await command.ExecuteReaderAsync(Ct);
            for (var i = 0; i < 10; i++)
            {
                Assert.True(await reader.ReadAsync(Ct));
            }
        }

        Assert.Equal(1L, await ScalarAsync(connection, "SELECT 1"));
    }

    [Fact]
    public async Task LargeValues_CrossIntact()
    {
        await using var connection = await OpenAsync();
        var text = new string('é', 1_500_000);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT @t";
        AddParameter(command, "@t", text);

        var back = await command.ExecuteScalarAsync(Ct);

        Assert.Equal(text, back);
    }

    [Fact]
    public async Task DriverError_ArrivesTyped_AndTheConnectionSurvives()
    {
        await using var connection = await OpenAsync();

        var error = await Assert.ThrowsAsync<RemoteDbException>(() => ScalarAsync(connection, "SELECT * FROM table_that_is_missing"));

        Assert.Equal(RemoteFailureKind.Driver, error.Kind);
        Assert.Equal(1L, await ScalarAsync(connection, "SELECT 1"));
    }

    // Any process of the same user can find the pipe; only the one that knows the token may talk to the driver.
    [Theory]
    [InlineData("the-token", 2, true)]
    [InlineData("the-tokeN", 2, false)]
    [InlineData("the-toke", 2, false)]
    [InlineData("", 2, false)]
    [InlineData("the-token", 1, false)]
    public async Task Handshake_WithoutTheTokenOrTheVersion_EndsTheHost(string sent, int version, bool accepted)
    {
        var pipeName = "mda-test-" + Guid.NewGuid().ToString("N");
        using var process = Process.Start(new ProcessStartInfo(Launch().HostPath, ["--pipe", pipeName]) { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            await process.StandardInput.WriteLineAsync("the-token");
            await process.StandardInput.FlushAsync(Ct);
            await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(20_000, Ct);

            using var frame = new MemoryStream();
            await using (var writer = new BinaryWriter(frame, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(0);
                writer.Write((byte)1); // hello
                writer.Write(sent);
                writer.Write(version);
                writer.Seek(0, SeekOrigin.Begin);
                writer.Write((int)frame.Length - 4);
            }

            await pipe.WriteAsync(frame.ToArray(), Ct);
            var header = new byte[5];
            var read = await pipe.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, Ct);

            if (accepted)
            {
                Assert.Equal(5, read);
                Assert.Equal(101, header[4]); // hello accepted
            }
            else
            {
                Assert.Equal(0, read);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
                limit.CancelAfter(TimeSpan.FromSeconds(20));
                await process.WaitForExitAsync(limit.Token);
                Assert.Equal(4, process.ExitCode);
            }
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
    }

    [Fact]
    public async Task UnknownProvider_IsRefused()
    {
        var connection = new RemoteDbConnection(Launch(), "not-allowed") { ConnectionString = "x" };

        var error = await Assert.ThrowsAsync<RemoteDbException>(() => connection.OpenAsync(Ct));

        Assert.Equal(RemoteFailureKind.Protocol, error.Kind);
        Assert.Equal(ConnectionState.Closed, connection.State);
    }

    [Fact]
    public async Task KillingTheHost_DuringAQuery_ReportsHostCrashed_AndTheParentLives()
    {
        await using var connection = await OpenAsync();
        var pid = connection.HostProcessId!.Value;
        var query = ScalarAsync(connection, "SELECT test_sleep(60000)");
        await Task.Delay(500, Ct);

        using (var host = Process.GetProcessById(pid))
        {
            host.Kill();
        }

        var error = await Assert.ThrowsAsync<RemoteDbException>(() => query);

        Assert.Equal(RemoteFailureKind.HostCrashed, error.Kind);
        await using var another = await OpenAsync();
        Assert.Equal(1L, await ScalarAsync(another, "SELECT 1"));
    }

    [Fact]
    public async Task NativeCrash_ReportsHostCrashed()
    {
        await using var connection = await OpenAsync();

        var error = await Assert.ThrowsAsync<RemoteDbException>(() => ScalarAsync(connection, "SELECT test_crash()"));

        Assert.Equal(RemoteFailureKind.HostCrashed, error.Kind);
    }

    [Fact]
    public async Task SilentHost_IsKilledAfterTheIdleTimeout()
    {
        await using var connection = await OpenAsync(Launch(idle: TimeSpan.FromSeconds(2)));
        var started = Stopwatch.GetTimestamp();

        var error = await Assert.ThrowsAsync<RemoteDbException>(() => ScalarAsync(connection, "SELECT test_mute()"));

        Assert.Equal(RemoteFailureKind.HostUnresponsive, error.Kind);
        Assert.InRange(Stopwatch.GetElapsedTime(started), TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task LongQuery_WithAHealthyHost_IsNotMistakenForAHang()
    {
        await using var connection = await OpenAsync(Launch(idle: TimeSpan.FromSeconds(2)));

        // Four seconds of work with no row: only the heartbeats tell the parent the host is alive.
        Assert.Equal(1L, await ScalarAsync(connection, "SELECT test_sleep(4000)"));
    }

    [Fact]
    public async Task Cancel_ThatTheDriverCannotObey_KillsTheHostAfterTheGrace()
    {
        await using var connection = await OpenAsync(Launch(grace: TimeSpan.FromSeconds(1)));
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT test_sleep(60000)";
        var started = Stopwatch.GetTimestamp();
        cancel.CancelAfter(300);

        var error = await Assert.ThrowsAsync<RemoteDbException>(() => command.ExecuteScalarAsync(cancel.Token));

        Assert.Equal(RemoteFailureKind.CancelTimeout, error.Kind);
        Assert.InRange(Stopwatch.GetElapsedTime(started), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(8));
    }

    [Fact]
    public async Task EachConnection_GetsItsOwnHostProcess()
    {
        var connections = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => OpenAsync()));
        try
        {
            var pids = connections.Select(c => c.HostProcessId).ToArray();

            Assert.Equal(4, pids.Distinct().Count());
            Assert.DoesNotContain(Environment.ProcessId, pids.Select(p => p!.Value));
        }
        finally
        {
            foreach (var c in connections)
            {
                await c.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task TheHost_GetsAMemoryLimit_AndTheSearchPathOfTheNativeLibrary()
    {
        var nativeDirectory = Directory.CreateTempSubdirectory("mda-native-").FullName;
        try
        {
            await using var connection = await OpenAsync(Launch() with { MaxManagedMemoryMiB = 512, NativeLibraryDirectory = nativeDirectory });

            var limit = Convert.ToString(await ScalarAsync(connection, "SELECT test_env('DOTNET_GCHeapHardLimit')"), System.Globalization.CultureInfo.InvariantCulture);
            var path = Convert.ToString(await ScalarAsync(connection, $"SELECT test_env('{(OperatingSystem.IsWindows() ? "PATH" : "LD_LIBRARY_PATH")}')"), System.Globalization.CultureInfo.InvariantCulture);

            Assert.Equal((512L * 1024 * 1024).ToString("x", System.Globalization.CultureInfo.InvariantCulture), limit);
            Assert.StartsWith(nativeDirectory, path, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(nativeDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task WhenTheParentDies_TheHostEndsByItself()
    {
        // The parent is simulated by starting the helper by hand and closing its standard input, which is what the
        // operating system does to a dead parent's pipe.
        var host = Launch();
        var info = new ProcessStartInfo(host.HostPath, ["--pipe", "mda-orphan-" + Guid.NewGuid().ToString("N")])
        {
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = Process.Start(info)!;
        await process.StandardInput.WriteLineAsync("token".AsMemory(), Ct);
        await process.StandardInput.FlushAsync(Ct);

        process.StandardInput.Close();

        Assert.True(await Task.Run(() => process.WaitForExit(5000), Ct));
    }

    [Fact]
    public async Task Close_EndsTheHostProcess()
    {
        var connection = await OpenAsync();
        var pid = connection.HostProcessId!.Value;

        await connection.CloseAsync();

        var ended = await Task.Run(() =>
        {
            try
            {
                using var host = Process.GetProcessById(pid);
                return host.WaitForExit(5000);
            }
            catch (ArgumentException)
            {
                return true;
            }
        }, Ct);
        Assert.True(ended);
    }

    [Fact]
    public async Task TheConnectionString_NeverAppearsInTheCommandLineOrInFiles()
    {
        var marker = "poc-secret-" + Guid.NewGuid().ToString("N");
        await using var connection = await OpenAsync(connectionString: $"Data Source=file:{marker}?mode=memory&cache=private");
        Assert.Equal(1L, await ScalarAsync(connection, "SELECT 1"));

        var commandLine = ReadCommandLine(connection.HostProcessId!.Value);

        Assert.NotNull(commandLine);
        Assert.DoesNotContain(marker, commandLine, StringComparison.Ordinal);
        Assert.DoesNotContain(marker, Environment.GetEnvironmentVariables().Values.Cast<object?>().Select(v => v?.ToString()).Aggregate(string.Empty, (a, b) => a + b), StringComparison.Ordinal);
        Assert.Empty(FilesContaining(marker));
    }

    [Fact]
    public async Task Integrity_AMissingManifestOrAWrongHashStopsTheStart()
    {
        var withoutManifest = Launch() with { RequireIntegrity = true };
        var missing = await Assert.ThrowsAsync<RemoteDbException>(() => new RemoteDbConnection(withoutManifest, "sqlite").OpenAsync(Ct));
        Assert.Equal(RemoteFailureKind.HostStartFailed, missing.Kind);
        Assert.Contains("manifest", missing.Message, StringComparison.OrdinalIgnoreCase);

        var directory = Directory.CreateTempSubdirectory("mda-integrity-").FullName;
        try
        {
            var fake = Path.Combine(directory, "host.exe");
            await File.WriteAllTextAsync(fake, "not the real helper", Ct);
            await File.WriteAllTextAsync(Path.Combine(directory, HostLaunchOptions.ManifestName), new string('0', 64) + "  host.exe", Ct);

            var wrong = await Assert.ThrowsAsync<RemoteDbException>(
                () => new RemoteDbConnection(new HostLaunchOptions(fake), "sqlite").OpenAsync(Ct));

            Assert.Equal(RemoteFailureKind.HostStartFailed, wrong.Kind);
            Assert.Contains("hash", wrong.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task AMissingHost_FailsWithATypedError()
    {
        var connection = new RemoteDbConnection(new HostLaunchOptions(Path.Combine(AppContext.BaseDirectory, "nowhere", "host.exe"), RequireIntegrity: false), "sqlite");

        var error = await Assert.ThrowsAsync<RemoteDbException>(() => connection.OpenAsync(Ct));

        Assert.Equal(RemoteFailureKind.HostStartFailed, error.Kind);
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static string? ReadCommandLine(int pid)
    {
        if (OperatingSystem.IsLinux())
        {
            return File.ReadAllText($"/proc/{pid}/cmdline").Replace('\0', ' ');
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

    private static List<string> FilesContaining(string marker)
    {
        var hits = new List<string>();
        var needle = System.Text.Encoding.UTF8.GetBytes(marker);
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true };
        foreach (var file in Directory.EnumerateFiles(Path.GetTempPath(), "*", options))
        {
            try
            {
                var info = new FileInfo(file);
                if (info.Length is 0 or > 4_000_000 || DateTime.UtcNow - info.LastWriteTimeUtc > TimeSpan.FromMinutes(10))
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

        return hits;
    }
}
