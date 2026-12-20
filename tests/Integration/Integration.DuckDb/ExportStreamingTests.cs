using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.Connectors.DuckDb;
using MyDataAdministrator.Engines.ImportExport;

namespace MyDataAdministrator.IntegrationTests.DuckDb;

/// <summary>
/// Export of one million rows (Sprint 18, RNF-MDA-007): the connector streams to the real writers without
/// materializing the result, so memory stays flat whatever the size. The time goes to the output, with no assertion.
/// </summary>
public sealed class ExportStreamingTests : IAsyncLifetime
{
    private const long Rows = 1_000_000;
    private const long MemoryBudgetBytes = 96L * 1024 * 1024;

    private const string Sql = """
        SELECT i AS id, 'name ' || i::VARCHAR AS name, (i * 1.25)::DECIMAL(18,2) AS amount,
               TIMESTAMP '2026-01-01 00:00:00' + INTERVAL (i) SECOND AS at, i % 7 = 0 AS flag
        FROM range(1000000) t(i)
        """;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-export", Guid.NewGuid().ToString("N"));
    private readonly DuckDbConnector _connector = new(TimeProvider.System);
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        var options = new ConnectionOptions(":memory:", null, null, null, false, false, TimeSpan.FromSeconds(5), new Dictionary<string, string>());
        var opened = await _connector.ConnectionFactory.OpenAsync(options, Ct);
        Assert.True(opened.IsSuccess, opened.Error?.ToString());
        _session = opened.Value;
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _session.DisposeAsync();
        }

        Directory.Delete(_directory, recursive: true);
    }

    [Theory]
    [InlineData(ExportFormat.Csv)]
    [InlineData(ExportFormat.JsonLines)]
    public async Task OneMillionRows_AreWrittenWithBoundedMemory(ExportFormat format)
    {
        var factory = new ServiceCollection().AddMdaImportExport().BuildServiceProvider().GetRequiredService<IExportWriterFactory>();
        var path = Path.Combine(_directory, "out." + format);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        GC.Collect();
        var baseline = GC.GetTotalMemory(forceFullCollection: true);
        long peak = 0;

        long count;
        await using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous))
        {
            var writer = factory.Create(file, format, new ExportOptions(), _connector.LiteralFormatter).Value;
            await using (writer)
            {
                var sink = new WriterSink(writer, used => peak = Math.Max(peak, used));
                var streamed = await _connector.StreamingExecutor.StreamAsync(
                    _session!, new DatabaseCommand(Sql, new Dictionary<string, object?>(), 300, true), sink, Ct);
                Assert.True(streamed.IsSuccess, streamed.Error?.ToString());
                await writer.CompleteAsync(Ct);
                count = streamed.Value.Rows;
            }
        }

        Assert.Equal(Rows, count);
        var lines = 0L;
        using (var reader = new StreamReader(path))
        {
            while (await reader.ReadLineAsync(Ct) is not null)
            {
                lines++;
            }
        }

        Assert.Equal(format == ExportFormat.Csv ? Rows + 1 : Rows, lines);
        Assert.True(peak - baseline < MemoryBudgetBytes, $"Memory grew by {(peak - baseline) / (1024 * 1024)} MiB.");
        TestContext.Current.SendDiagnosticMessage($"{format}: {Rows} rows, {new FileInfo(path).Length / (1024 * 1024)} MiB in {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds:F1} s, +{(peak - baseline) / (1024 * 1024)} MiB");
    }

    private sealed class WriterSink(IExportWriter writer, Action<long> sample) : IRowSink
    {
        private long _rows;

        public async ValueTask BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken) =>
            await writer.BeginAsync(columns, cancellationToken);

        public async ValueTask<bool> WriteRowAsync(object?[] row, CancellationToken cancellationToken)
        {
            await writer.WriteRowAsync(row, cancellationToken);
            if (++_rows % 50_000 == 0)
            {
                sample(GC.GetTotalMemory(forceFullCollection: false));
            }

            return true;
        }
    }
}
