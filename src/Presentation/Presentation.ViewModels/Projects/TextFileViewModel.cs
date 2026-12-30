using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Projects;

/// <summary>A script or text file of a project edited without a connection. Nothing here executes.</summary>
public sealed partial class TextFileViewModel : PageViewModel
{
    private readonly IScriptFileService _files;
    private readonly ScriptEncoding _encoding;
    private string? _stamp;
    private int _savedVersion;

    internal TextFileViewModel(IScriptFileService files, IEditorDocument document, ScriptFileContent content)
    {
        _files = files;
        Document = document;
        FilePath = content.Path;
        _encoding = content.Encoding;
        _stamp = content.Stamp;
        document.SetText(content.Text);
        _savedVersion = document.Version;
        document.Changed += (_, _) =>
        {
            IsDirty = Document.Version != _savedVersion;
            OnPropertyChanged(nameof(Title));
        };
    }

    /// <summary>Full path of the file.</summary>
    public string FilePath { get; }

    /// <summary>The text.</summary>
    public IEditorDocument Document { get; }

    /// <inheritdoc />
    public override string Title => IsDirty ? Path.GetFileName(FilePath) + " *" : Path.GetFileName(FilePath);

    /// <summary>Whether there are changes not saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private bool _isDirty;

    /// <summary>Whether the page asks before closing with unsaved changes.</summary>
    [ObservableProperty]
    private bool _isAskingToClose;

    /// <summary>The question before closing.</summary>
    public IReadOnlyList<string> CloseLines => [Strings.Format(Strings.TextFileUnsaved, Path.GetFileName(FilePath))];

    /// <summary>Whether the user accepted losing the changes.</summary>
    internal bool CloseAccepted { get; private set; }

    /// <summary>Closes the page; set by the panel.</summary>
    internal Action<TextFileViewModel>? Close { get; set; }

    /// <summary>Opens the file in a session, after choosing a connection; set by the panel.</summary>
    internal Func<TextFileViewModel, Task>? Connect { get; set; }

    /// <summary>Reads the file again, after another tool changed it; only for a page without changes.</summary>
    internal async Task ReloadAsync()
    {
        if (ScriptFileStore.Stamp(FilePath) is not { } now || now == _stamp)
        {
            return;
        }

        var read = await _files.ReadAsync(FilePath, CancellationToken.None);
        if (read.IsSuccess && !IsDirty)
        {
            _stamp = read.Value.Stamp;
            Document.SetText(read.Value.Text);
            _savedVersion = Document.Version;
            IsDirty = false;
            OnPropertyChanged(nameof(Title));
        }
    }

    /// <summary>Saves the file.</summary>
    [RelayCommand]
    private async Task SaveAsync()
    {
        if (_stamp is not null && ScriptFileStore.Stamp(FilePath) is { } now && now != _stamp)
        {
            _stamp = now;
            UserNotices.Post(true, Strings.Format(Strings.ScriptChangedOutside, Path.GetFileName(FilePath)));
            return;
        }

        var version = Document.Version;
        var result = await _files.WriteAsync(FilePath, Document.GetText(), _encoding, CancellationToken.None);
        if (result.IsFailure)
        {
            UserNotices.Post(true, Strings.Format(Strings.ScriptSaveFailed, Messages.Translate(result.Error!.Message)));
            return;
        }

        _savedVersion = version;
        _stamp = ScriptFileStore.Stamp(FilePath);
        IsDirty = Document.Version != _savedVersion;
        UserNotices.Post(false, Strings.Format(Strings.EditorSaved, Path.GetFileName(FilePath)));
    }

    [RelayCommand]
    private Task OpenConnectedAsync() => Connect?.Invoke(this) ?? Task.CompletedTask;

    [RelayCommand]
    private void CloseAnyway()
    {
        CloseAccepted = true;
        Close?.Invoke(this);
    }

    [RelayCommand]
    private void KeepEditing() => IsAskingToClose = false;
}
