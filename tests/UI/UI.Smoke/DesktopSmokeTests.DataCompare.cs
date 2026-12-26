using Avalonia.Controls;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Compare;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>The data tab of the Compare page (RF-MDA-045).</summary>
public sealed partial class DesktopSmokeTests
{
    [Fact]
    public async Task DataCompare_ComparesConfirmsAndSynchronizes()
    {
        var files = new[] { Path.Combine(_directory, "dados-origem.db"), Path.Combine(_directory, "dados-destino.db") };
        string[] sql =
        [
            "CREATE TABLE clientes (id INTEGER PRIMARY KEY, nome TEXT, saldo NUMERIC, foto BLOB);" +
            "INSERT INTO clientes VALUES (1, 'Ana', 10.5, NULL), (2, 'Bruno', 20, x'01'), (3, 'Carla', 30, NULL)",
            "CREATE TABLE clientes (id INTEGER PRIMARY KEY, nome TEXT, saldo NUMERIC, foto BLOB);" +
            "INSERT INTO clientes VALUES (1, 'Ana', 10.5, NULL), (2, 'Bruna', 25, x'01'), (9, 'Zeca', 1, NULL)",
        ];
        for (var i = 0; i < files.Length; i++)
        {
            await using var connection = new SqliteConnection($"Data Source={files[i]};Pooling=False");
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = sql[i];
            await command.ExecuteNonQueryAsync(Ct);
        }

        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var create = scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>();
            foreach (var (name, path) in new[] { ("origem", files[0]), ("destino", files[1]) })
            {
                Assert.True((await create.ExecuteAsync(new CreateConnectionRequest(name, "sqlite", "Local", "None", path, null, null, null, false, false, 15), Ct)).IsSuccess);
            }
        }

        await HeadlessSession.Current.Dispatch(
            async Task<bool> () =>
            {
                var window = Show();
                var shell = (ShellViewModel)window.DataContext!;
                await shell.ConnectPage.OnNavigatedToAsync();
                foreach (var connection in shell.ConnectionsPage.Connections.ToList())
                {
                    await connection.OpenCommand.ExecuteAsync(null);
                }

                var page = shell.Pages.OfType<CompareViewModel>().Single();
                await page.OnNavigatedToAsync();
                var origin = page.Sources.Single(s => s.Workspace?.Profile.Name == "origem").Workspace!;
                await shell.ShowDataCompareAsync(origin, null, "clientes");
                var data = page.Data;
                page.Current = page.Sources.Single(s => s.Workspace?.Profile.Name == "destino");
                await data.Loading;
                data.SourceTable = data.SourceTables.Single(t => t.Table.Name == "clientes");
                await data.Loading;
                data.TargetTable = data.TargetTables.Single(t => t.Table.Name == "clientes");
                await data.Loading;
                Pump();
                Assert.Equal(4, data.Columns.Count);
                Assert.False(data.Delete);

                await data.CompareCommand.ExecuteAsync(null);
                Pump();
                Assert.True(data.HasResult, data.Status);
                Assert.Equal(3, data.Differences.Count);
                var scroll = window.GetVisualDescendants().OfType<DataCompareView>().Single().FindAncestorOfType<ScrollViewer>()!;
                scroll.ScrollToEnd();
                Pump();
                Snapshot(window, "40-data-compare-result");

                data.Delete = true;
                await data.SyncCommand.ExecuteAsync(null);
                Pump();
                Assert.True(data.HasPendingConfirmation, data.Status);
                Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "ConfirmationYesButton" && b.IsEffectivelyVisible);
                Snapshot(window, "41-data-compare-confirm");

                await data.ConfirmCommand.ExecuteAsync(null);
                Pump();
                Assert.True(data.HasResult, data.Status);
                Assert.Empty(data.Differences);
                Snapshot(window, "42-data-compare-synchronized");

                page.SelectedTab = 0;
                Pump();
                Snapshot(window, "43-compare-structure");

                foreach (var workspace in page.Sources.Where(s => s.Workspace is not null).Select(s => s.Workspace!).ToList())
                {
                    await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
                }

                window.Close();
                return true;
            },
            Ct);
    }
}
