namespace MyDataAdministrator.Application.Contracts.Tasks;

/// <summary>What a saved task holds.</summary>
public enum SavedTaskKind
{
    /// <summary>A script, opened in the editor to be run there.</summary>
    Script,

    /// <summary>A backup path, filled in the backup page.</summary>
    Backup,
}

/// <summary>A task saved by the user for a connection, run on demand; there is no schedule.</summary>
/// <param name="Id">Identifier; empty for a new task.</param>
/// <param name="ConnectionId">Connection it belongs to.</param>
/// <param name="Name">Name shown.</param>
/// <param name="Kind">What it holds.</param>
/// <param name="Content">The script, or the backup path.</param>
public sealed record SavedTaskDto(Guid Id, Guid ConnectionId, string Name, SavedTaskKind Kind, string Content);
