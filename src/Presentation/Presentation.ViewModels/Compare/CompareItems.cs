using System.Collections.ObjectModel;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Compare;

/// <summary>A structure that can be compared: an open connection (read when comparing) or a model file already loaded.</summary>
public sealed class CompareSource
{
    /// <summary>Creates a source taken from an open connection.</summary>
    /// <param name="workspace">The workspace of the connection.</param>
    public CompareSource(SessionWorkspaceViewModel workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        Label = workspace.Title;
        Attach(workspace);
    }

    /// <summary>Creates a source taken from a model file.</summary>
    /// <param name="fileName">Name of the file.</param>
    /// <param name="snapshot">The structure in the file.</param>
    public CompareSource(string fileName, SchemaSnapshot snapshot)
    {
        Snapshot = snapshot;
        Label = fileName;
    }

    /// <summary>Text shown in the list.</summary>
    public string Label { get; }

    /// <summary>The open session of the connection; null for a model file and while the session is closed.</summary>
    public SessionWorkspaceViewModel? Workspace { get; private set; }

    /// <summary>The connection, when the source is one: it outlives its sessions.</summary>
    public ConnectionProfileDto? Profile { get; private set; }

    /// <summary>Whether the source is a connection, even with its session closed.</summary>
    public bool IsConnection => Profile is not null;

    /// <summary>The database opened besides the connection's own, to open it again (ADR-MDA-072).</summary>
    internal string? OpenedDatabase { get; private set; }

    /// <summary>Which database the last session reached.</summary>
    internal string Database { get; private set; } = string.Empty;

    /// <summary>The session, or an ID that no session has.</summary>
    internal Guid SessionId => Workspace?.Session.SessionId.Value ?? Guid.Empty;

    internal void Attach(SessionWorkspaceViewModel workspace)
    {
        Workspace = workspace;
        Profile = workspace.Profile;
        OpenedDatabase = workspace.OpenedDatabase;
        Database = string.Join('|', Profile.ConnectorId, Profile.Endpoint, Profile.DatabaseOrCatalog, workspace.Session.ServerIdentity);
    }

    // The workspace of a closed session must not be kept alive by the list.
    internal void Detach() => Workspace = null;

    /// <summary>The structure, when the source is a model file.</summary>
    public SchemaSnapshot? Snapshot { get; }
}

/// <summary>One result of the comparison and how much attention it asks for.</summary>
public sealed class CompareLineViewModel(string text, CompareSeverity severity) : ViewModelBase
{
    /// <summary>What was found.</summary>
    public string Text { get; } = text;

    /// <summary>Red, orange or green.</summary>
    public CompareSeverity Severity { get; } = severity;

    /// <summary>Name of the severity, for the tooltip, screen readers and the exported files.</summary>
    public string SeverityText => Severity switch
    {
        CompareSeverity.Severe => Strings.CompareSeveritySevere,
        CompareSeverity.Medium => Strings.CompareSeverityMedium,
        _ => Strings.CompareSeverityNotice,
    };

    /// <summary>Whether the red icon shows.</summary>
    public bool IsSevere => Severity == CompareSeverity.Severe;

    /// <summary>Whether the orange icon shows.</summary>
    public bool IsMedium => Severity == CompareSeverity.Medium;

    /// <summary>Whether the green icon shows.</summary>
    public bool IsNotice => Severity == CompareSeverity.Notice;
}

/// <summary>How far the copy of a table went.</summary>
public enum CopyStage
{
    /// <summary>Analysed, still to be copied.</summary>
    Planned,

    /// <summary>The rows are in the target.</summary>
    Copied,

    /// <summary>The copy ended without this table: nothing of it was written or kept.</summary>
    NotCopied,

    /// <summary>The table that made the copy fail.</summary>
    Failed,

    /// <summary>The connection dropped during the commit: the rows may or may not be there.</summary>
    Unknown,
}

/// <summary>One line of the summary of the copy.</summary>
public sealed class CopySummaryRow(CopyTableSummary table, CopyStage stage, bool replace) : ViewModelBase
{
    /// <summary>Table name.</summary>
    public string Table { get; } = table.Table;

    /// <summary>Rows in the source.</summary>
    public long SourceRows { get; } = table.SourceRows;

    /// <summary>Rows the target had before the copy.</summary>
    public long TargetRows { get; } = table.TargetRows;

    /// <summary>Rows written by the copy.</summary>
    public long RowsCopied { get; } = table.RowsCopied;

    /// <summary>What happened, or will happen.</summary>
    public string State { get; } = (stage, replace && table.TargetRows > 0) switch
    {
        _ when table.Skipped => Strings.CompareSummarySkipped,
        (CopyStage.Copied, true) => Strings.CompareSummaryReplaced,
        (CopyStage.Copied, false) => Strings.CompareSummaryCopied,
        (CopyStage.NotCopied, _) => Strings.CompareSummaryNotCopied,
        (CopyStage.Failed, _) => Strings.CompareSummaryFailed,
        (CopyStage.Unknown, _) => Strings.CompareSummaryUnknown,
        (_, true) => Strings.CompareSummaryToReplace,
        _ => Strings.CompareSummaryToCopy,
    };
}

/// <summary>One group of results: its title and the lines under it.</summary>
public sealed class CompareGroupViewModel(string title, IEnumerable<CompareLineViewModel> lines) : ViewModelBase
{
    /// <summary>Title with the count.</summary>
    public string Title { get; } = title;

    /// <summary>The lines.</summary>
    public ObservableCollection<CompareLineViewModel> Lines { get; } = [.. lines];
}
