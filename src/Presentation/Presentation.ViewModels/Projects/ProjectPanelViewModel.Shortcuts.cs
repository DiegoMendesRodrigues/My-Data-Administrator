namespace MyDataAdministrator.Presentation.ViewModels.Projects;

/// <summary>Favorites and bookmarks of the project panel.</summary>
public sealed partial class ProjectPanelViewModel
{
    partial void RenameShortcut(ProjectNodeViewModel node)
    {
    }

    private partial Task RemoveShortcutAsync(ProjectNodeViewModel node) => Task.CompletedTask;

    private partial Task OpenShortcutAsync(ProjectNodeViewModel node) => Task.CompletedTask;
}
