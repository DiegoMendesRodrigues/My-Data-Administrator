using System.Globalization;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.ViewModels;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>The generator of fictitious data (RF-MDA-036).</summary>
public sealed partial class DesktopSmokeTests
{
    [Fact]
    public async Task GenerateData_PreviewsConfirmsAndReports()
    {
        var file = Path.Combine(_directory, "gerador.db");
        await using (var connection = new SqliteConnection($"Data Source={file};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE clientes (id INTEGER PRIMARY KEY, nome TEXT NOT NULL, email TEXT NOT NULL UNIQUE, cpf TEXT, cidade TEXT, nascimento DATE);
                CREATE TABLE pedidos (id INTEGER PRIMARY KEY, cliente_id INTEGER NOT NULL REFERENCES clientes (id), total DECIMAL(10,2) NOT NULL);
                CREATE TABLE lotes (id INTEGER PRIMARY KEY, quantidade INTEGER NOT NULL CHECK (quantidade < 0))
                """;
            await command.ExecuteNonQueryAsync(Ct);
        }

        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var create = scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>();
            Assert.True((await create.ExecuteAsync(new CreateConnectionRequest("loja", "sqlite", "Production", "None", file, null, null, null, false, false, 15), Ct)).IsSuccess);
        }

        await HeadlessSession.Current.Dispatch(
            async Task<bool> () =>
            {
                var window = Show();
                var shell = (ShellViewModel)window.DataContext!;
                await shell.ConnectPage.OnNavigatedToAsync();
                await shell.Explorer.LoadHiddenAsync();
                await shell.ConnectionsPage.Connections.Single(c => c.Name == "loja").OpenCommand.ExecuteAsync(null);
                await shell.LastNavigation;
                Pump();
                Assert.True(shell.CanGenerateData);

                var workspace = shell.CurrentWorkspace!;
                var model = workspace.GenerateData();
                var dialog = new GenerateDataWindow { DataContext = model, Width = 900, Height = 660 };
                dialog.Show();
                await model.LoadAsync();
                foreach (var name in new[] { "pedidos", "lotes" })
                {
                    model.TableToAdd = model.AvailableTables.Single(t => t.Label == "main." + name);
                    await model.AddTableCommand.ExecuteAsync(null);
                }

                Pump();
                Assert.Equal(3, model.Tables.Count);
                Assert.Contains(model.Tables, t => t.Key == "main.clientes" && !t.Plan.Chosen);
                model.Tables.Single(t => t.Key == "main.pedidos").Rows = "200";
                Pump();
                Snapshot(dialog, "90-generate-tables");

                await model.NextCommand.ExecuteAsync(null);
                Pump();
                Assert.True(model.IsColumns, model.Status);
                model.SelectedTable = model.Tables.Single(t => t.Key == "main.clientes");
                Pump();
                Snapshot(dialog, "91-generate-columns");

                await model.NextCommand.ExecuteAsync(null);
                Pump();
                Assert.True(model.IsPreview, model.Status);
                model.SelectedPreview = model.Previews.Single(p => p.Table == "main.clientes");
                Pump();
                Assert.Equal(model.SelectedPreview.Columns.Count * (model.SelectedPreview.Rows.Count + 1), dialog.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "PreviewGrid").Children.Count);
                // The title counts the rows shown, not the most it could show.
                Assert.Contains(model.SelectedPreview.Rows.Count.ToString(CultureInfo.InvariantCulture), model.StepTitle, StringComparison.Ordinal);
                Snapshot(dialog, "92-generate-preview");

                await model.NextCommand.ExecuteAsync(null);
                Pump();
                Assert.True(model.HasPendingConfirmation, model.Status);
                Assert.Contains(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "ConfirmationYesButton" && b.IsEffectivelyVisible);
                Snapshot(dialog, "93-generate-confirm");

                await model.ConfirmCommand.ExecuteAsync(null);
                Pump();
                Assert.True(model.IsReport, model.Status);
                Assert.Equal(3, model.Results.Count);
                Assert.Contains(model.Results, r => r.IsFailure);
                Snapshot(dialog, "94-generate-report");

                // What closing the window does, after everything ended.
                model.Stop();
                dialog.Close();
                await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
                window.Close();
                return true;
            },
            Ct);

        await using var check = new SqliteConnection($"Data Source={file};Pooling=False");
        await check.OpenAsync(Ct);
        await using var count = check.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM pedidos";
        Assert.Equal(200, Convert.ToInt32(await count.ExecuteScalarAsync(Ct), CultureInfo.InvariantCulture));
    }
}
