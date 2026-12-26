using Avalonia.Controls;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Items;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>
/// The window of one document or key (ADR-MDA-080, ADR-MDA-081) renders without a server: a SQLite session stands in, and
/// its use case refuses the write, which the window shows.
/// </summary>
public sealed partial class DesktopSmokeTests
{
    [Fact]
    public async Task ItemEditWindow_ShowsTheForms_AndARefusal()
    {
        var file = Path.Combine(_directory, "item.db");
        await using (var connection = new SqliteConnection($"Data Source={file};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
        }

        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var create = scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>();
            Assert.True((await create.ExecuteAsync(new CreateConnectionRequest("itens", "sqlite", "Local", "None", file, null, null, null, false, false, 15), Ct)).IsSuccess);
        }

        await HeadlessSession.Current.Dispatch(
            async Task<bool> () =>
            {
                var window = Show();
                var shell = (ShellViewModel)window.DataContext!;
                await shell.ConnectPage.OnNavigatedToAsync();
                await shell.Explorer.LoadHiddenAsync();
                await shell.ConnectionsPage.Connections.Single(c => c.Name == "itens").OpenCommand.ExecuteAsync(null);
                await shell.LastNavigation;
                Pump();
                var workspace = shell.CurrentWorkspace!;

                var key = new KeyEditViewModel(workspace, 0, [], string.Empty, KeyEditMode.New, () => Task.CompletedTask);
                var keyWindow = new ItemEditWindow { DataContext = key };
                keyWindow.Show();
                await key.LoadAsync();
                key.KeyName = "pessoa:1";
                key.ItemText = "Ana";
                Pump();
                Assert.Contains(keyWindow.GetVisualDescendants().OfType<TextBox>(), t => t.Name == "NewKeyName" && t.IsEffectivelyVisible);
                await key.CreateCommand.ExecuteAsync(null);
                Pump();
                Assert.True(key.StatusIsError);
                Snapshot(keyWindow, "95-item-new-key");
                keyWindow.Close();

                var document = new DocumentEditViewModel(workspace, "table/main/itens", "itens", null, DocumentEditMode.New, () => Task.CompletedTask);
                var documentWindow = new ItemEditWindow { DataContext = document };
                documentWindow.Show();
                await document.LoadAsync();
                Pump();
                Assert.Contains(documentWindow.GetVisualDescendants().OfType<Button>(), b => b.Name == "DocumentReviewButton" && b.IsEffectivelyVisible);
                Snapshot(documentWindow, "96-item-new-document");
                documentWindow.Close();

                await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
                window.Close();
                return true;
            },
            Ct);
    }
}
