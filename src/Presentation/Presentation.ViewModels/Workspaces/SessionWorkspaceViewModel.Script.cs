using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>What the menu of the SQL editor does to the script: file actions and changes to the text.</summary>
public sealed partial class SessionWorkspaceViewModel
{
    /// <summary>Runs the current statement and keeps the results already shown.</summary>
    [RelayCommand]
    private async Task ExecuteInNewResultAsync()
    {
        if (HasTabs && ActiveTab.ExecuteCommand.CanExecute(true))
        {
            ActiveTab.KeepResults = true;
            await ActiveTab.ExecuteCommand.ExecuteAsync(true);
        }
    }

    /// <summary>Rewrites the selection, or the current line; <see cref="SqlTextTransform.Format"/> takes the whole script.</summary>
    public void TransformText(SqlTextTransform transform)
    {
        if (!HasTabs)
        {
            return;
        }

        var (start, length) = Range(wholeDocument: transform == SqlTextTransform.Format);
        var text = ActiveTab.Document.GetText(start, length);
        var changed = _formatter.Apply(DialectId, text, transform);
        if (changed != text)
        {
            ActiveTab.Document.Replace(start, length, changed);
        }
    }

    /// <summary>Turns the lines of the selection into comments, or back into SQL.</summary>
    public void CommentLines(bool comment)
    {
        if (!HasTabs)
        {
            return;
        }

        var all = ActiveTab.Document.GetText();
        var (start, length) = Range(wholeDocument: false);

        // Whole lines, also when the selection starts or ends in the middle of one.
        var from = start == 0 ? 0 : all.LastIndexOf('\n', start - 1) + 1;
        var end = start + length;
        if (length > 0 && all[end - 1] == '\n')
        {
            end--;
        }

        var to = all.IndexOf('\n', end);
        to = to < 0 ? all.Length : to;
        var lines = all[from..to].Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var indent = lines[i].Length - lines[i].TrimStart(' ', '\t').Length;
            var rest = lines[i][indent..];
            if (comment && rest.TrimEnd('\r').Length > 0)
            {
                lines[i] = lines[i][..indent] + "-- " + rest;
            }
            else if (!comment && rest.StartsWith("--", StringComparison.Ordinal))
            {
                lines[i] = lines[i][..indent] + (rest.StartsWith("-- ", StringComparison.Ordinal) ? rest[3..] : rest[2..]);
            }
        }

        ActiveTab.Document.Replace(from, to - from, string.Join('\n', lines));
    }

    private (int Start, int Length) Range(bool wholeDocument)
    {
        var document = ActiveTab.Document;
        if (wholeDocument && document.Selection.IsEmpty)
        {
            return (0, document.Length);
        }

        if (!document.Selection.IsEmpty)
        {
            return (document.Selection.Start, document.Selection.Length);
        }

        var all = document.GetText();
        var caret = Math.Clamp(document.CaretOffset, 0, all.Length);
        var from = caret == 0 ? 0 : all.LastIndexOf('\n', caret - 1) + 1;
        var to = all.IndexOf('\n', caret);
        return (from, (to < 0 ? all.Length : to) - from);
    }

    /// <summary>Gives the script another name; a saved one is renamed on disk, keeping its folder.</summary>
    public async Task RenameScriptAsync(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var tab = ActiveTab;
        name = name.Trim();
        if (!HasTabs || name.Length == 0 || name == tab.Name)
        {
            return;
        }

        if (tab.FilePath is not { } path)
        {
            tab.Rename(name);
            ScheduleDraftSave();
            return;
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            tab.ShowStatus(Strings.ScriptNameInvalid, error: true);
            return;
        }

        var target = Path.Combine(Path.GetDirectoryName(path)!, Path.HasExtension(name) ? name : name + ".sql");
        try
        {
            // Never over another file.
            await Task.Run(() => File.Move(path, target, overwrite: false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            tab.ShowStatus(Strings.Format(Strings.ScriptRenameFailed, ex.Message), error: true);
            return;
        }

        tab.FilePath = target;
        ScheduleDraftSave();
    }

    /// <summary>Whether the active script has a saved text to go back to.</summary>
    public bool CanRevert => HasTabs && ActiveTab is { FilePath: not null, IsDirty: true };

    /// <summary>Reads the file of the active script again, giving up the changes.</summary>
    public async Task RevertScriptAsync()
    {
        if (!CanRevert)
        {
            return;
        }

        var tab = ActiveTab;
        var read = await _files.ReadAsync(tab.FilePath!, CancellationToken.None);
        if (read.IsFailure)
        {
            tab.ShowStatus(Strings.Format(Strings.ScriptOpenFailed, Messages.Translate(read.Error.Message)), error: true);
            return;
        }

        tab.Load(read.Value);
    }

    /// <summary>Writes a copy of the script to another file; the tab stays on its own file.</summary>
    [RelayCommand]
    private async Task ExportScriptAsync()
    {
        if (!HasTabs)
        {
            return;
        }

        var tab = ActiveTab;
        var suggested = tab.FilePath is null ? tab.Name + ".sql" : Path.GetFileName(tab.FilePath);
        if (await _files.PickSavePathAsync(suggested, CancellationToken.None) is not { } path)
        {
            return;
        }

        var written = await _files.WriteAsync(path, tab.Document.GetText(), tab.Encoding, CancellationToken.None);
        tab.ShowStatus(
            written.IsFailure ? Strings.Format(Strings.ScriptSaveFailed, Messages.Translate(written.Error.Message)) : Strings.Format(Strings.ScriptExported, path),
            error: written.IsFailure);
    }
}
