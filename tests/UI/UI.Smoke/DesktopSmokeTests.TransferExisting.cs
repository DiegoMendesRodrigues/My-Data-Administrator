using Avalonia.Controls;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Presentation.ViewModels;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>Transferring into a table that already has rows (ADR-MDA-082).</summary>
public sealed partial class DesktopSmokeTests
{
    [Fact]
    public async Task TransferIntoATableWithRows_OffersTheChoices()
    {
        var from = await DatabaseAsync("origem.db", "(1, 'novo 1'), (2, 'novo 2'), (3, 'novo 3')");
        var to = await DatabaseAsync("destino.db", "(1, 'antigo 1'), (9, 'antigo 9')");
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var create = scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>();
            foreach (var (name, path) in new[] { ("origem", from), ("destino", to) })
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

                var page = shell.Pages.OfType<MyDataAdministrator.Presentation.ViewModels.Transfer.TransferViewModel>().Single();
                shell.CurrentPage = page;
                Pump();
                page.SourceConnection = page.Connections.Single(w => w.Profile.Name == "origem");
                page.TargetConnection = page.Connections.Single(w => w.Profile.Name == "destino");
                for (var i = 0; i < 200 && (page.SourceTables.Count == 0 || page.TargetTables.Count == 0); i++)
                {
                    await Task.Delay(10, Ct);
                }

                page.SourceTable = page.SourceTables.Single(t => t.Table.Name == "usuarios");
                page.TargetTable = page.TargetTables.Single(t => t.Table.Name == "usuarios");
                await page.AnalyzeCommand.ExecuteAsync(null);
                Pump();
                Assert.True(page.HasTargetRows, page.Status);
                Assert.True(page.IsSkip);
                Assert.False(page.CanAppend);
                var shown = window.GetVisualDescendants().OfType<RadioButton>().Where(b => b.GroupName == "TransferExisting" && b.IsEffectivelyVisible);
                Assert.Equal(["TransferSkipMode", "TransferReplaceMode"], shown.Select(b => b.Name));
                Snapshot(window, "32-transfer-existing-skip");

                page.IsReplace = true;
                for (var i = 0; i < 200 && !page.HasPendingConfirmation; i++)
                {
                    await Task.Delay(10, Ct);
                }

                Pump();
                Assert.True(page.HasPendingConfirmation, page.Status);
                Assert.True(page.Pending!.Confirmation!.Destructive);
                Snapshot(window, "33-transfer-existing-replace");

                page.IsSkip = true;
                for (var i = 0; i < 200 && !(page.HasPendingConfirmation && !page.Pending!.Confirmation!.Destructive); i++)
                {
                    await Task.Delay(10, Ct);
                }

                await page.ConfirmCommand.ExecuteAsync(null);
                Pump();
                Assert.False(page.StatusIsError, page.Status);
                Snapshot(window, "34-transfer-existing-done");

                foreach (var workspace in page.Connections.ToList())
                {
                    await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
                }

                window.Close();
                return true;
            },
            Ct);

        // What was there stays as it was; only the new keys came in.
        await using var check = new SqliteConnection($"Data Source={to};Pooling=False");
        await check.OpenAsync(Ct);
        await using var read = check.CreateCommand();
        read.CommandText = "SELECT group_concat(id || ':' || nome, ';') FROM (SELECT * FROM usuarios ORDER BY id)";
        Assert.Equal("1:antigo 1;2:novo 2;3:novo 3;9:antigo 9", await read.ExecuteScalarAsync(Ct));
    }

    private async Task<string> DatabaseAsync(string name, string rows)
    {
        var path = Path.Combine(_directory, name);
        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE usuarios (id INTEGER PRIMARY KEY, nome TEXT NOT NULL); INSERT INTO usuarios VALUES " + rows;
        await command.ExecuteNonQueryAsync(Ct);
        return path;
    }
}
