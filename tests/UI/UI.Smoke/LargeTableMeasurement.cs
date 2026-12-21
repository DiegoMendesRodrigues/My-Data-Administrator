using System.Diagnostics;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.Application.Contracts.Import;
using MyDataAdministrator.Desktop;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>
/// Manual benchmark of a 100,000-row table through the real application services (SQLite, the real host):
/// paging the grid, sorting and filtering on the server, exporting and importing, and drawing a grid page
/// (Fase-4-aceite.md). Not part of the normal run: <c>MyDataAdministrator.UI.Smoke.exe -explicit only</c>,
/// with MDA_MEASURE_OUT set to a file.
/// </summary>
public sealed class LargeTableMeasurement
{
    private const int Rows = 100_000;
    private const int PageSize = 500;

    [Fact(Explicit = true)]
    public async Task Measure100kRows()
    {
        var ct = TestContext.Current.CancellationToken;
        var output = Environment.GetEnvironmentVariable("MDA_MEASURE_OUT") ?? Path.Combine(Path.GetTempPath(), "mda-measure-100k.txt");
        File.WriteAllText(output, string.Empty);
        void Log(string text) => File.AppendAllText(output, text + Environment.NewLine);

        var directory = Path.Combine(Path.GetTempPath(), "mda-100k-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var dbPath = Path.Combine(directory, "big.db");
        await using (var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False"))
        {
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE big (id INTEGER PRIMARY KEY, name TEXT NOT NULL, city TEXT, amount REAL, created TEXT);";
            await command.ExecuteNonQueryAsync(ct);
            await using var transaction = connection.BeginTransaction();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO big (name, city, amount, created) VALUES ($n, $c, $a, $d)";
            var n = command.Parameters.Add("$n", SqliteType.Text);
            var c = command.Parameters.Add("$c", SqliteType.Text);
            var a = command.Parameters.Add("$a", SqliteType.Real);
            var d = command.Parameters.Add("$d", SqliteType.Text);
            for (var i = 0; i < Rows; i++)
            {
                n.Value = "Customer " + i;
                c.Value = "City " + (i % 997);
                a.Value = i * 1.37;
                d.Value = "2026-01-" + ((i % 28) + 1).ToString("00", CultureInfo.InvariantCulture);
                await command.ExecuteNonQueryAsync(ct);
            }

            await transaction.CommitAsync(ct);
        }

        var host = DesktopHost.Build([], new AppPaths(Path.Combine(directory, "data")));
        await host.StartAsync(ct);
        try
        {
            await using var scope = host.Services.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            Assert.True((await sp.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(ct)).IsSuccess);
            var profile = (await sp.GetRequiredService<ICreateConnectionUseCase>().ExecuteAsync(
                new CreateConnectionRequest("big", "sqlite", "Local", "None", dbPath, null, null, null, false, false, 15), ct)).Value;
            var session = (await sp.GetRequiredService<IOpenSessionUseCase>().ExecuteAsync(profile.Id, ct)).Value;
            var browse = sp.GetRequiredService<IBrowseTableDataUseCase>();
            var sessionId = session.SessionId.Value;
            const string objectId = "table/main/big";
            Log("step;detail;ms;rows;note");

            var sw = Stopwatch.StartNew();
            var first = (await browse.ExecuteAsync(new BrowseTableRequest(sessionId, objectId, null, [], [], PageSize, null, 0), ct)).Value;
            Log(Line("first page (500 rows, by key)", sw.ElapsedMilliseconds, first.Page.Rows.Count, string.Empty));

            // Every page of the table by key (200 pages), the way the grid's "Next" button does it.
            var columns = first.Columns;
            var keysetTimes = new List<double>();
            var total = 0L;
            var page = first;
            var all = Stopwatch.StartNew();
            while (true)
            {
                total += page.Page.Rows.Count;
                if (!page.Page.HasMoreRows || page.NextKey is null)
                {
                    break;
                }

                sw.Restart();
                page = (await browse.ExecuteAsync(new BrowseTableRequest(sessionId, objectId, columns, [], [], PageSize, page.NextKey, 0), ct)).Value;
                keysetTimes.Add(sw.Elapsed.TotalMilliseconds);
            }

            Log(Line("all pages by key", all.ElapsedMilliseconds, total, string.Create(CultureInfo.InvariantCulture, $"{keysetTimes.Count} pages, avg {keysetTimes.Average():F1} ms, max {keysetTimes.Max():F1} ms")));

            sw.Restart();
            var deep = (await browse.ExecuteAsync(new BrowseTableRequest(sessionId, objectId, columns, [new BrowseSort("city", false)], [], PageSize, null, 99_500), ct)).Value;
            Log(Line("last page sorted by city (offset 99,500)", sw.ElapsedMilliseconds, deep.Page.Rows.Count, "server-side sort, no index"));

            sw.Restart();
            var sorted = (await browse.ExecuteAsync(new BrowseTableRequest(sessionId, objectId, columns, [new BrowseSort("amount", true)], [], PageSize, null, 0), ct)).Value;
            Log(Line("first page sorted by amount desc", sw.ElapsedMilliseconds, sorted.Page.Rows.Count, string.Empty));

            sw.Restart();
            var filtered = (await browse.ExecuteAsync(new BrowseTableRequest(sessionId, objectId, columns, [], [new BrowseFilterDto("name", BrowseOperator.Contains, "9999")], PageSize, null, 0), ct)).Value;
            Log(Line("filter name contains '9999'", sw.ElapsedMilliseconds, filtered.Page.Rows.Count, string.Empty));

            // Drawing one grid page (500 rows) in the real view, headless.
            await HeadlessSession.Current.Dispatch(
                () =>
                {
                    var grid = new ResultGridViewModel(1, first.Page);
                    var window = new Window { Content = new ResultGridView { DataContext = grid }, Width = 1200, Height = 700 };
                    var draw = Stopwatch.StartNew();
                    window.Show();
                    Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                    Dispatcher.UIThread.RunJobs();
                    Log(Line("draw a 500-row grid page (headless)", draw.ElapsedMilliseconds, first.Page.Rows.Count, string.Empty));
                    window.Close();
                },
                ct);

            // Export the whole table.
            var export = sp.GetRequiredService<IExportDataUseCase>();
            foreach (var format in new[] { ExportFormat.Csv, ExportFormat.Json, ExportFormat.Xlsx })
            {
                var path = Path.Combine(directory, "export." + format.ToString().ToLowerInvariant());
                sw.Restart();
                var report = (await export.ExecuteAsync(
                    new ExportRequest(sessionId, objectId, columns, [], [], null, format, new ExportOptions(), path, true), null, ct)).Value;
                Log(Line("export " + format, sw.ElapsedMilliseconds, report.RowsWritten, $"{report.Bytes / 1048576.0:F1} MB"));
            }

            // Import the CSV back into an empty copy of the table.
            await using (var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False"))
            {
                await connection.OpenAsync(ct);
                await using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE big_copy (id INTEGER PRIMARY KEY, name TEXT NOT NULL, city TEXT, amount REAL, created TEXT);";
                await command.ExecuteNonQueryAsync(ct);
            }

            var csv = Path.Combine(directory, "export.csv");
            var options = new ImportFileOptions(ImportFormat.Csv);
            var preview = sp.GetRequiredService<IPreviewImportUseCase>();
            var mapping = (await preview.ExecuteAsync(new ImportPreviewRequest(sessionId, "table/main/big_copy", csv, options), ct)).Value.SuggestedMapping;
            var import = sp.GetRequiredService<IImportDataUseCase>();
            sw.Restart();
            var analysis = (await import.ExecuteAsync(new ImportRequest(sessionId, "table/main/big_copy", csv, options, mapping), null, ct)).Value;
            Log(Line("import analysis (no database change)", sw.ElapsedMilliseconds, analysis.RowsRead, "reads and validates the file"));
            sw.Restart();
            var applied = (await import.ExecuteAsync(
                new ImportRequest(sessionId, "table/main/big_copy", csv, options, mapping, ConfirmationToken: analysis.Confirmation?.Token), null, ct)).Value;
            Log(Line("import applied (one transaction)", sw.ElapsedMilliseconds, applied.RowsInserted, $"applied={applied.Applied} {applied.ErrorCode}"));
        }
        finally
        {
            await host.StopAsync(CancellationToken.None);
            if (host is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }

            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // A file still held by the process: the temp folder is left behind.
            }
        }
    }

    private static string Line(string step, long ms, long rows, string note) =>
        string.Create(CultureInfo.InvariantCulture, $"{step};;{ms};{rows};{note}");
}
