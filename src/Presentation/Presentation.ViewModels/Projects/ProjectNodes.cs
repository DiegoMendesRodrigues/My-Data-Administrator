using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace MyDataAdministrator.Presentation.ViewModels.Projects;

/// <summary>What a node of the project tree stands for.</summary>
public enum ProjectNodeKind
{
    /// <summary>A folder of the disk.</summary>
    Folder,

    /// <summary>A file of the disk.</summary>
    File,

    /// <summary>A symbolic link or junction, never followed.</summary>
    Link,

    /// <summary>The list of connections of the project.</summary>
    Connections,

    /// <summary>A connection alias.</summary>
    Connection,

    /// <summary>The favorites of the connections of the project.</summary>
    Favorites,

    /// <summary>A favorite object.</summary>
    Favorite,

    /// <summary>The bookmarks of the project.</summary>
    Bookmarks,

    /// <summary>A marked line.</summary>
    Bookmark,
}

/// <summary>A node of the project tree.</summary>
public sealed partial class ProjectNodeViewModel(ProjectNodeKind kind, string name, string path = "") : ViewModelBase
{
    /// <summary>What it is.</summary>
    public ProjectNodeKind Kind { get; } = kind;

    /// <summary>Text shown.</summary>
    public string Name { get; } = name;

    /// <summary>Relative path of a file or folder; alias of a connection.</summary>
    public string Path { get; } = path;

    /// <summary>Extra text: the connection of a script, or why something is not opened.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _detail = string.Empty;

    /// <summary>Git status letter, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _badge = string.Empty;

    /// <summary>What the Git letter means.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _badgeText = string.Empty;

    /// <summary>Whether the node is open.</summary>
    [ObservableProperty]
    private bool _isExpanded;

    /// <summary>The object behind a favorite or bookmark node.</summary>
    public object? Data { get; init; }

    /// <summary>Nodes inside this one.</summary>
    public ObservableCollection<ProjectNodeViewModel> Children { get; } = [];

    /// <summary>Name, detail and status for screen readers.</summary>
    public string AccessibleName => string.Join(", ", new[] { Name, Detail, BadgeText }.Where(t => t.Length > 0));

    /// <summary>Whether it is a folder of the disk.</summary>
    public bool IsFolder => Kind == ProjectNodeKind.Folder;

    /// <summary>Whether it is a file.</summary>
    public bool IsFile => Kind == ProjectNodeKind.File;

    /// <summary>Whether it is a file, folder or link of the disk.</summary>
    public bool IsOnDisk => Kind is ProjectNodeKind.File or ProjectNodeKind.Folder or ProjectNodeKind.Link;

    /// <summary>Whether it is a favorite.</summary>
    public bool IsFavorite => Kind == ProjectNodeKind.Favorite;

    /// <summary>Whether it is a connection alias.</summary>
    public bool IsConnection => Kind == ProjectNodeKind.Connection;

    /// <summary>Whether it is the list of connections.</summary>
    public bool IsConnections => Kind == ProjectNodeKind.Connections;

    /// <summary>Whether it is a bookmark.</summary>
    public bool IsBookmark => Kind == ProjectNodeKind.Bookmark;

    /// <summary>Whether it is a favorite or a bookmark.</summary>
    public bool IsShortcut => Kind is ProjectNodeKind.Favorite or ProjectNodeKind.Bookmark;

    /// <summary>Whether it is one of the lists of the application.</summary>
    public bool IsSection => Kind is ProjectNodeKind.Connections or ProjectNodeKind.Favorites or ProjectNodeKind.Bookmarks;

    /// <summary>Whether it can be opened.</summary>
    public bool CanOpen => IsFile || IsShortcut || IsConnection;

    /// <summary>Whether it can be renamed.</summary>
    public bool CanRename => IsFile || IsFolder || IsShortcut || IsConnection;

    /// <summary>Whether it can be deleted or removed.</summary>
    public bool CanDelete => IsOnDisk || IsShortcut || IsConnection;
}
