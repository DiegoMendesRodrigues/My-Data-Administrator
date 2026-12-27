using Avalonia;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Editor;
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
                // The panel is laid out on a later pass on a slow runner.
                await WaitUntilAsync(() => window.GetVisualDescendants().OfType<ProjectPanelView>().SingleOrDefault()?.IsEffectivelyVisible == true);

                // The GitHub page opens without an account and asks only for a token.
                shell.NavigateCommand.Execute(shell.GitHubPage);
                await shell.LastNavigation;
                Pump();
                var gitHub = window.GetVisualDescendants().OfType<GitHubView>().Single();
                Assert.True(gitHub.IsEffectivelyVisible);
                Assert.False(shell.GitHubPage!.HasAccount);
                Assert.False(shell.GitHubPage.StatusIsError);
                Snapshot(window, "39-github");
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
                // A favorite opens the data of the table again.
                var table = (await workspace.FindNodePathByIdAsync("table/main/clientes"))![^1];
                await panel.AddFavoriteAsync(table);
                var favorite = panel.Nodes.Single(n => n.Kind == ProjectNodeKind.Favorites).Children.Single();
                Assert.Equal("main.clientes", favorite.Name);
                await panel.OpenCommand.ExecuteAsync(favorite);
                Pump();
                Assert.NotEmpty(workspace.ActiveTab.Results);

                // A bookmark follows the editing and is found again.
                workspace.Document.SetText("SELECT 1;\n-- marca\nSELECT 2;");
                ((IBookmarkableDocument)workspace.Document).GoToLine(2);
                shell.ToggleBookmarkCommand.Execute(null);
                await WaitUntilAsync(() => panel.Nodes.Single(n => n.Kind == ProjectNodeKind.Bookmarks).Children.Any(n => n.Name == "clientes.sql:2"));
                workspace.Document.Replace(0, 0, "-- antes\n");
                Assert.Equal(3, Assert.Single(((IBookmarkableDocument)workspace.Document).Marks).Line);
                Pump();
                Assert.Contains(window.GetVisualDescendants().OfType<MyDataAdministrator.Presentation.Controls.Editor.BookmarkMargin>(), _ => true);
                Snapshot(window, "42-project-bookmark");

                // A real click beside a line marks it, and another one removes the mark.
                var area = window.GetVisualDescendants().OfType<AvaloniaEdit.Editing.TextArea>().First(a => a.IsEffectivelyVisible);
                var margin = area.LeftMargins.OfType<MyDataAdministrator.Presentation.Controls.Editor.BookmarkMargin>().Single();
                var y = area.TextView.VisualLines[0].VisualTop - area.TextView.VerticalOffset + (area.TextView.DefaultLineHeight / 2);
                var point = margin.TranslatePoint(new Point(margin.Bounds.Width / 2, y), window)!.Value;
                foreach (var expected in new[] { 2, 1 })
                {
                    window.MouseMove(point);
                    window.MouseDown(point, Avalonia.Input.MouseButton.Left);
                    window.MouseUp(point, Avalonia.Input.MouseButton.Left);
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    Assert.Equal(expected, ((IBookmarkableDocument)workspace.Document).Marks.Count);
                }

                var mark = panel.Nodes.Single(n => n.Kind == ProjectNodeKind.Bookmarks).Children.Single();
                panel.DeleteCommand.Execute(mark);
                await WaitUntilAsync(() => panel.Nodes.Single(n => n.Kind == ProjectNodeKind.Bookmarks).Children.Count == 0);
                Assert.Empty(((IBookmarkableDocument)workspace.Document).Marks);

                // Git: start a repository, stage, commit and read the history.
                var git = shell.GitPage!;
                shell.NavigateCommand.Execute(git);
                await shell.LastNavigation;
                await git.RefreshCommand.ExecuteAsync(null);
                if (!git.NeedsGitFolder)
                {
                    Assert.True(git.CanInit, git.Message);
                    // An unsaved script refuses what would change files.
                    await git.InitCommand.ExecuteAsync(null);
                    Assert.True(git.StatusIsError);
                    await workspace.SaveCommand.ExecuteAsync(null);
                    await git.InitCommand.ExecuteAsync(null);
                    Assert.True(git.IsReady, git.Message + git.Status);
                    File.AppendAllText(
                        Path.Combine(panel.SelectedProject!.RootPath, ".git", "config"),
                        "\n[user]\n\tname = Teste\n\temail = teste@example.invalid\n[commit]\n\tgpgsign = false\n");
                    await git.AddAllCommand.ExecuteAsync(null);
                    Assert.NotEmpty(git.Staged);
                    git.SelectedStaged = git.Staged.First(s => s.Change.Path.EndsWith(".sql", StringComparison.Ordinal));
                    await WaitUntilAsync(() => git.Diff.Count > 0);
                    git.CommitMessage = "primeiro";
                    Pump();
                    Snapshot(window, "43-git-changes");
                    await git.CommitCommand.ExecuteAsync(null);
                    if (git.Question is not null)
                    {
                        await git.AnswerCommand.ExecuteAsync(null);
                    }

                    Assert.Empty(git.Staged);
                    git.TabIndex = 1;
                    await WaitUntilAsync(() => git.Commits.Count == 1);
                    git.SelectedCommit = git.Commits[0];
                    await WaitUntilAsync(() => git.CommitFiles.Count > 0);
                    Pump();
                    Snapshot(window, "44-git-history");
                    git.TabIndex = 2;
                    await WaitUntilAsync(() => git.Branches.Count == 1);
                }

                window.Close();
                return true;
            },
            Ct);
    }
}
