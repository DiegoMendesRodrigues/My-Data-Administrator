using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Projects;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>The "Projeto" tab of the left panel (RF-MDA-008, CA-MDA-016).</summary>
public sealed partial class DesktopSmokeTests
{
    [Fact]
    public async Task Project_ScriptsOpenAsTextOrInTheSession_AndAreNeverOverwrittenSilently()
    {
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var create = scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>();
            Assert.True((await create.ExecuteAsync(new CreateConnectionRequest("loja", "sqlite", "Local", "None", TargetPath, null, null, null, false, false, 15), Ct)).IsSuccess);
        }

        var folder = Path.Combine(_directory, "vendas");
        await HeadlessSession.Current.Dispatch(
            async Task<bool> () =>
            {
                var window = Show();
                var shell = (ShellViewModel)window.DataContext!;
                await shell.ConnectPage.OnNavigatedToAsync();
                await shell.Explorer.LoadHiddenAsync();
                var panel = shell.Project!;

                shell.NewProjectCommand.Execute(null);
                Pump();
                Assert.True(window.GetVisualDescendants().OfType<ProjectPanelView>().Single().IsEffectivelyVisible);
                (panel.Prompt!.Text, panel.Prompt.Folder) = ("Vendas", folder);
                await panel.AcceptPromptCommand.ExecuteAsync(null);
                await WaitUntilAsync(() => panel.Nodes.Any(n => n.Path == "Scripts"));

                panel.NewScriptCommand.Execute(null);
                panel.Prompt!.Text = "clientes";
                await panel.AcceptPromptCommand.ExecuteAsync(null);
                Pump();
                var page = Assert.IsType<TextFileViewModel>(shell.CurrentPage);
                var file = Path.Combine(folder, "Scripts", "clientes.sql");
                Assert.Equal(file, page.FilePath);
                Snapshot(window, "40-project-text-file");

                page.Document.SetText("SELECT 1;");
                Assert.True(page.IsDirty);
                await page.SaveCommand.ExecuteAsync(null);
                Assert.Equal("SELECT 1;", await File.ReadAllTextAsync(file, Ct));

                // Changed outside: the first save only warns.
                await File.WriteAllTextAsync(file, "SELECT 'outside';", Ct);
                page.Document.SetText("SELECT 2;");
                await page.SaveCommand.ExecuteAsync(null);
                Assert.Equal("SELECT 'outside';", await File.ReadAllTextAsync(file, Ct));
                Assert.True(page.IsDirty);

                // Closing with changes asks first.
                shell.CloseTabCommand.Execute(page);
                Assert.True(page.IsAskingToClose);
                Assert.Contains(page, shell.OpenTabs);
                await page.SaveCommand.ExecuteAsync(null);
                Assert.Equal("SELECT 2;", await File.ReadAllTextAsync(file, Ct));
                shell.CloseTabCommand.Execute(page);
                Assert.DoesNotContain(page, shell.OpenTabs);

                // With a connection, the script opens in the editor of its session and nothing runs.
                var node = panel.Nodes.Single(n => n.Path == "Scripts").Children.Single(n => n.Name == "clientes.sql");
                panel.SetConnectionCommand.Execute(node);
                panel.Prompt!.Choice = panel.Prompt.Choices.Single(c => c.Label == "loja");
                Pump();
                Assert.Equal("loja", panel.Prompt.Choice?.Label);
                await panel.AcceptPromptCommand.ExecuteAsync(null);
                Assert.True(panel.Nodes.SelectMany(n => n.Children).Any(n => n.Name == "clientes.sql" && n.Detail.StartsWith("SQLite", StringComparison.Ordinal)),
                    panel.Warning);

                await panel.OpenCommand.ExecuteAsync(panel.Nodes.Single(n => n.Path == "Scripts").Children.Single(n => n.Name == "clientes.sql"));
                Pump();
                var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
                Assert.Equal(file, workspace.ActiveTab.FilePath);
                Assert.Equal("SELECT 2;", workspace.Document.GetText());
                Assert.Empty(workspace.ActiveTab.Results);
                Snapshot(window, "41-project-session");

                Assert.DoesNotContain(TargetPath, await File.ReadAllTextAsync(Path.Combine(folder, "mda-project.json"), Ct), StringComparison.OrdinalIgnoreCase);
                window.Close();
                return true;
            },
            Ct);
    }
}
