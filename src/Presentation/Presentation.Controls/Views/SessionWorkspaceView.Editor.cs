using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The menu of the SQL editor; its keys are the ones of the shortcut list.</summary>
public partial class SessionWorkspaceView
{
    private void OnEditorMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is not ContextMenu menu || TopLevel.GetTopLevel(this)?.DataContext is not ShellViewModel shell)
        {
            return;
        }

        foreach (var item in menu.GetLogicalDescendants().OfType<MenuItem>())
        {
            if (item.Tag is not string tag)
            {
                continue;
            }

            // The clipboard entries of the Edit menu have no id of their own.
            if (shell.Shortcuts.Keys.TryGetValue(tag, out var keys))
            {
                item.InputGesture = ShortcutGestures.ToKeyGesture.Convert(keys, typeof(KeyGesture), null, CultureInfo.InvariantCulture) as KeyGesture;
            }

            if (item.Name == "EditorRevertItem")
            {
                item.IsEnabled = (DataContext as SessionWorkspaceViewModel)?.CanRevert == true;
            }
        }
    }

    private void OnEditorMenu(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string id })
        {
            _ = RunAsync(id);
        }
    }

    /// <summary>Does one entry of the editor menu.</summary>
    public async Task RunAsync(string id)
    {
        if (DataContext is not SessionWorkspaceViewModel workspace || !workspace.HasTabs)
        {
            return;
        }

        switch (id)
        {
            case "execute" or "executeScript":
                if (workspace.ActiveTab.ExecuteCommand.CanExecute(id == "execute"))
                {
                    await workspace.ActiveTab.ExecuteCommand.ExecuteAsync(id == "execute");
                }

                break;
            case "executeNewResult":
                await workspace.ExecuteInNewResultCommand.ExecuteAsync(null);
                break;
            case "renameScript":
                if (TopLevel.GetTopLevel(this) is Window owner
                    && await new TextPromptWindow(Strings.EditorRenameScript, Strings.RenameConnectionLabel, workspace.ActiveTab.Name,
                        n => string.IsNullOrWhiteSpace(n) ? Strings.GroupNameRequired : null).ShowDialog<string?>(owner) is { } name)
                {
                    await workspace.RenameScriptAsync(name);
                }

                break;
            case "revertScript":
                if (workspace.CanRevert && TopLevel.GetTopLevel(this) is Window parent
                    && await new ConfirmWindow(Strings.EditorRevert, Strings.Format(Strings.EditorRevertQuestion, workspace.ActiveTab.Name), Strings.EditorRevert)
                        .ShowDialog<bool>(parent))
                {
                    await workspace.RevertScriptAsync();
                }

                break;
            case "importScript":
                await workspace.OpenFileCommand.ExecuteAsync(null);
                break;
            case "exportScript":
                await workspace.ExportScriptCommand.ExecuteAsync(null);
                break;
            case "formatSql":
                workspace.TransformText(SqlTextTransform.Format);
                break;
            case "upperCase":
                workspace.TransformText(SqlTextTransform.Upper);
                break;
            case "lowerCase":
                workspace.TransformText(SqlTextTransform.Lower);
                break;
            case "removeSpaces":
                workspace.TransformText(SqlTextTransform.RemoveSpaces);
                break;
            case "trimStart":
                workspace.TransformText(SqlTextTransform.TrimStart);
                break;
            case "trimEnd":
                workspace.TransformText(SqlTextTransform.TrimEnd);
                break;
            case "commentLines" or "uncommentLines":
                workspace.CommentLines(id == "commentLines");
                break;
            case "complete":
                await SqlEditorHost.ShowCompletionAsync();
                break;
            case "addNextOccurrence":
                SqlEditorHost.AddNextOccurrence();
                break;
            case "selectAllOccurrences":
                SqlEditorHost.SelectAllOccurrences();
                break;
            case "cut":
                SqlEditorHost.Cut();
                break;
            case "copy":
                SqlEditorHost.Copy();
                break;
            case "paste":
                SqlEditorHost.Paste();
                break;
            case "editorSelectAll":
                SqlEditorHost.SelectAll();
                break;
        }
    }
}
