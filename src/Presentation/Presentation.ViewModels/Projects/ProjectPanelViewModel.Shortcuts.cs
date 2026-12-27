using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Projects;

/// <summary>Favorites (RF-MDA-017) and bookmarks (RF-MDA-027) of the project panel.</summary>
public sealed partial class ProjectPanelViewModel
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(2);

    // The documents of the open files of the project whose marks are kept, with where each one is.
    private readonly Dictionary<IBookmarkableDocument, (Guid Project, string Path, EventHandler Changed, EventHandler<EditorDocumentChangedEventArgs> Edited)> _tracked = [];
    private readonly Dictionary<IBookmarkableDocument, CancellationTokenSource> _pending = [];
    private IReadOnlyList<FavoriteDto> _favorites = [];
    private IReadOnlyList<BookmarkDto> _bookmarks = [];

    /// <summary>The open documents and their files; set by the shell.</summary>
    internal Func<IEnumerable<(IEditorDocument Document, string Path)>> OpenDocuments { get; set; } = () => [];

    private async Task ReadMarksAsync(Guid? projectId)
    {
        var favorites = await useCases.RunAsync<IFavoriteUseCases, Result<IReadOnlyList<FavoriteDto>>>(u => u.ListAsync(CancellationToken.None));
        _favorites = favorites.IsSuccess ? favorites.Value : [];
        _bookmarks = [];
        if (projectId is { } id)
        {
            var bookmarks = await useCases.RunAsync<IBookmarkUseCases, Result<IReadOnlyList<BookmarkDto>>>(u => u.ListAsync(id, CancellationToken.None));
            _bookmarks = bookmarks.IsSuccess ? bookmarks.Value : [];
        }
    }

    // With a project, the favorites of its connections; without one, all of them.
    private void AddSections(ObservableCollection<ProjectNodeViewModel> roots)
    {
        var linked = _details?.Links.Values.ToHashSet();
        var profiles = Explorer.Profiles.ToDictionary(p => p.Id, p => p.Name);
        var favorites = new ProjectNodeViewModel(ProjectNodeKind.Favorites, Strings.ProjectFavorites);
        var folders = new Dictionary<string, ProjectNodeViewModel>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var favorite in _favorites.Where(f => linked is null || linked.Contains(f.ConnectionId)))
        {
            var parent = favorites.Children;
            if (favorite.Folder.Length > 0)
            {
                if (!folders.TryGetValue(favorite.Folder, out var folder))
                {
                    folders[favorite.Folder] = folder = new ProjectNodeViewModel(ProjectNodeKind.Favorites, favorite.Folder, favorite.Folder) { IsExpanded = true };
                    favorites.Children.Add(folder);
                }

                parent = folder.Children;
            }

            parent.Add(new ProjectNodeViewModel(ProjectNodeKind.Favorite, favorite.Label, favorite.Id.ToString("D"))
            {
                Detail = profiles.GetValueOrDefault(favorite.ConnectionId.Value) ?? Strings.ProjectNotLinked,
                Data = favorite,
            });
        }

        roots.Add(favorites);
        if (_details is null)
        {
            return;
        }

        var bookmarks = new ProjectNodeViewModel(ProjectNodeKind.Bookmarks, Strings.ProjectBookmarks);
        foreach (var bookmark in _bookmarks)
        {
            var name = bookmark.Path[(bookmark.Path.LastIndexOf('/') + 1)..];
            bookmarks.Children.Add(new ProjectNodeViewModel(ProjectNodeKind.Bookmark, $"{name}:{bookmark.Line}", bookmark.Path)
            {
                Detail = bookmark.Label,
                Data = bookmark,
            });
        }

        roots.Add(bookmarks);
    }

    // ---- Favorites ----

    /// <summary>Adds a table, view or collection of a session to the favorites.</summary>
    public async Task AddFavoriteAsync(MetadataNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node is { IsPlaceholder: true } || node.Owner is not { } workspace)
        {
            return;
        }

        var item = node.Object;
        if (item.Kind is not (DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView or DatabaseObjectKind.Collection))
        {
            UserNotices.Post(true, Strings.FavoriteOnlyData);
            return;
        }

        var name = item.Schema is { Length: > 0 } schema ? $"{schema}.{item.Name}" : item.Name;
        var favorite = new FavoriteDto(
            Guid.NewGuid(), new Domain.Common.ConnectionId(workspace.Profile.Id), workspace.OpenedDatabase ?? string.Empty, item.Id,
            item.Kind.ToString(), name, name, string.Empty);
        if (!Failed(await useCases.RunAsync<IFavoriteUseCases, Result<Unit>>(u => u.SaveAsync(favorite, CancellationToken.None))))
        {
            UserNotices.Post(false, Strings.Format(Strings.FavoriteAdded, name));
            await RefreshAsync();
        }
    }

    /// <summary>Opens the data of a favorite in the session of its connection.</summary>
    private async Task OpenFavoriteAsync(FavoriteDto favorite)
    {
        if (Explorer.NodeOf(favorite.ConnectionId.Value) is not { } connection
            || await Explorer.EnsureSessionAsync(connection, favorite.Database) is not { } workspace)
        {
            return;
        }

        if (await workspace.FindNodePathByIdAsync(favorite.ObjectId) is not { } path)
        {
            Prompt = new ProjectPrompt(Strings.Format(Strings.FavoriteMissing, favorite.DisplayName)) { Accept = _ => RemoveFavoriteAsync(favorite) };
            return;
        }

        Explorer.Reveal(workspace, path);
        ShowPage(workspace);
        await workspace.OpenObjectAsync(path[^1]);
    }

    private async Task RemoveFavoriteAsync(FavoriteDto favorite)
    {
        if (!Failed(await useCases.RunAsync<IFavoriteUseCases, Result<Unit>>(u => u.RemoveAsync(favorite.Id, CancellationToken.None))))
        {
            await RefreshAsync();
        }
    }

    private void AskFavorite(FavoriteDto favorite, string question, string current, Func<string, FavoriteDto> change) =>
        Prompt = new ProjectPrompt(question)
        {
            HasText = true,
            Text = current,
            Accept = async prompt =>
            {
                var changed = change(prompt.Text);
                if (!Failed(await useCases.RunAsync<IFavoriteUseCases, Result<Unit>>(u => u.SaveAsync(changed, CancellationToken.None))))
                {
                    await RefreshAsync();
                }
            },
        };

    /// <summary>Puts a favorite in a folder of the list.</summary>
    [RelayCommand]
    private void MoveFavorite(ProjectNodeViewModel? node)
    {
        if ((node ?? SelectedNode)?.Data is FavoriteDto favorite)
        {
            AskFavorite(favorite, Strings.FavoriteFolder, favorite.Folder, folder => favorite with { Folder = folder });
        }
    }

    private void RenameShortcut(ProjectNodeViewModel node)
    {
        if (node.Data is FavoriteDto favorite)
        {
            AskFavorite(favorite, Strings.FavoriteName, favorite.Label, label => favorite with { Label = label });
        }
        else if (node.Data is BookmarkDto bookmark)
        {
            Prompt = new ProjectPrompt(Strings.BookmarkName)
            {
                HasText = true,
                Text = bookmark.Label,
                Accept = prompt => ChangeBookmarkAsync(bookmark, prompt.Text.Trim()),
            };
        }
    }

    private async Task RemoveShortcutAsync(ProjectNodeViewModel node)
    {
        if (node.Data is FavoriteDto favorite)
        {
            Prompt = new ProjectPrompt(Strings.Format(Strings.FavoriteRemove, favorite.Label)) { Accept = _ => RemoveFavoriteAsync(favorite) };
        }
        else if (node.Data is BookmarkDto bookmark)
        {
            await ChangeBookmarkAsync(bookmark, label: null);
        }
    }

    private async Task OpenShortcutAsync(ProjectNodeViewModel node)
    {
        if (node.Data is FavoriteDto favorite)
        {
            await OpenFavoriteAsync(favorite);
        }
        else if (node.Data is BookmarkDto bookmark && SelectedProject is { } project)
        {
            var opened = await OpenFileAsync(project.Id, bookmark.Path);
            var document = opened switch
            {
                TextFileViewModel page => page.Document,
                SqlEditorTabViewModel tab => tab.Document,
                _ => null,
            };
            if (document is IBookmarkableDocument marked)
            {
                Track(marked, project.Id, bookmark.Path);
                var (line, _) = BookmarkLines.Locate(marked.LineText, marked.LineCount, bookmark.Line, bookmark.LineHash);
                marked.GoToLine(line);
            }
        }
    }

    // ---- Bookmarks ----

    private readonly SemaphoreSlim _saving = new(1, 1);

    // Renames a stored bookmark, or removes it with a null label; an open file takes the change and saves it.
    private async Task ChangeBookmarkAsync(BookmarkDto bookmark, string? label)
    {
        var open = _tracked.FirstOrDefault(t => t.Value.Project == bookmark.ProjectId && t.Value.Path == bookmark.Path).Key;
        if (open is not null)
        {
            var (line, _) = BookmarkLines.Locate(open.LineText, open.LineCount, bookmark.Line, bookmark.LineHash);
            if (label is null)
            {
                if (open.Marks.Any(m => m.Line == line))
                {
                    open.ToggleMark(line);
                }
            }
            else
            {
                open.RenameMark(line, label);
            }

            await SaveMarksAsync(open);
        }
        else
        {
            var marks = _bookmarks
                .Where(b => b.Path == bookmark.Path && (label is not null || b.Id != bookmark.Id))
                .Select(b => b.Id == bookmark.Id ? b with { Label = label! } : b)
                .ToArray();
            Failed(await useCases.RunAsync<IBookmarkUseCases, Result<Unit>>(u =>
                u.ReplaceFileAsync(bookmark.ProjectId, bookmark.Path, marks, CancellationToken.None)));
        }

        await RefreshAsync();
    }

    /// <summary>Keeps the marks of every open file that belongs to the open project.</summary>
    internal void TrackOpenDocuments()
    {
        var open = OpenDocuments().ToArray();
        var documents = open.Select(o => o.Document).ToHashSet();

        // A closed file, or one of another project, is let go: its document must not stay in memory.
        foreach (var (document, place) in _tracked.Where(t => !documents.Contains(t.Key) || t.Value.Project != SelectedProject?.Id).ToArray())
        {
            document.MarksChanged -= place.Changed;
            document.Changed -= place.Edited;
            _tracked.Remove(document);
            if (_pending.Remove(document, out var pending))
            {
                pending.Cancel();
                pending.Dispose();
            }
        }

        if (SelectedProject is not { } project)
        {
            return;
        }

        foreach (var (document, path) in open)
        {
            if (document is IBookmarkableDocument marked && RelativePath(project, path) is { } relative)
            {
                Track(marked, project.Id, relative);
            }
        }
    }

    private static string? RelativePath(ProjectDto project, string path)
    {
        var relative = System.IO.Path.GetRelativePath(project.RootPath, path).Replace('\\', '/');
        return relative.StartsWith("../", StringComparison.Ordinal) || System.IO.Path.IsPathRooted(relative) ? null : relative;
    }

    private void Track(IBookmarkableDocument document, Guid projectId, string path)
    {
        if (_tracked.TryGetValue(document, out var known))
        {
            if (known.Project == projectId && known.Path == path)
            {
                return;
            }

            document.MarksChanged -= known.Changed;
            document.Changed -= known.Edited;
        }

        document.LoadMarks(_bookmarks.Where(b => b.ProjectId == projectId && b.Path == path).Select(b =>
        {
            var (line, found) = BookmarkLines.Locate(document.LineText, document.LineCount, b.Line, b.LineHash);
            return new LineMark(line, b.Label, !found);
        }));
        EventHandler changed = (_, _) => _ = SaveMarksAsync(document, refresh: true);
        EventHandler<EditorDocumentChangedEventArgs> edited = (_, _) => ScheduleSaveAsync(document);
        document.MarksChanged += changed;
        document.Changed += edited;
        _tracked[document] = (projectId, path, changed, edited);
    }

    // Lines move as the text is edited: they are written a moment after the typing stops.
    private async void ScheduleSaveAsync(IBookmarkableDocument document)
    {
        if (_pending.Remove(document, out var previous))
        {
            await previous.CancelAsync();
            previous.Dispose();
        }

        if (document.Marks.Count == 0)
        {
            return;
        }

        var cancellation = new CancellationTokenSource();
        _pending[document] = cancellation;
        try
        {
            await Task.Delay(SaveDelay, cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await SaveMarksAsync(document);
    }

    private async Task SaveMarksAsync(IBookmarkableDocument document, bool refresh = false)
    {
        if (!_tracked.TryGetValue(document, out var place))
        {
            return;
        }

        // One save at a time, each reading the marks when its turn comes: an older list never lands after a newer one.
        await _saving.WaitAsync();
        bool failed;
        try
        {
            var marks = document.Marks
                .Select(m => new BookmarkDto(Guid.NewGuid(), place.Project, place.Path, m.Line, BookmarkLines.Hash(document.LineText(m.Line)), m.Label))
                .ToArray();
            failed = Failed(await useCases.RunAsync<IBookmarkUseCases, Result<Unit>>(u =>
                u.ReplaceFileAsync(place.Project, place.Path, marks, CancellationToken.None)));
        }
        finally
        {
            _saving.Release();
        }

        if (!failed && refresh)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Marks or unmarks the line of the caret.</summary>
    internal void ToggleBookmark(IEditorDocument document)
    {
        TrackOpenDocuments();
        if (document is not IBookmarkableDocument marked || !_tracked.ContainsKey(marked))
        {
            UserNotices.Post(true, Strings.BookmarkNeedsProject);
        }
        else if (!marked.ToggleMark(marked.CaretLine))
        {
            UserNotices.Post(true, Strings.BookmarkLimit);
        }
    }

    /// <summary>Goes to the next or previous marked line of the document, around its ends.</summary>
    internal static void GoToBookmark(IEditorDocument document, bool forward)
    {
        if (document is not IBookmarkableDocument { Marks.Count: > 0 } marked)
        {
            return;
        }

        var lines = marked.Marks.Select(m => m.Line).ToArray();
        var line = marked.CaretLine;
        var target = forward
            ? lines.FirstOrDefault(l => l > line) is var next and > 0 ? next : lines[0]
            : lines.LastOrDefault(l => l < line) is var previous and > 0 ? previous : lines[^1];
        marked.GoToLine(target);
    }
}
