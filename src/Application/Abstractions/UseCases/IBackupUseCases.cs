using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Backup and restore with the server's own commands (RF-MDA-054, ADR-MDA-046). Always confirmed, audited, never scheduled.</summary>
public interface IBackupUseCases
{
    /// <summary>The commands that would be sent; nothing runs. <c>Unsupported</c> when the connector cannot do it.</summary>
    Task<Result<BackupPreviewDto>> PreviewAsync(BackupPreviewRequest request, CancellationToken cancellationToken);

    /// <summary>Runs it after the confirmation (first call returns it); refuses and audits on a read-only profile.</summary>
    Task<Result<BackupResultDto>> RunAsync(BackupRequest request, CancellationToken cancellationToken);

    /// <summary>The history, newest first.</summary>
    Task<Result<IReadOnlyList<BackupRunDto>>> ListRunsAsync(Guid? connectionId, CancellationToken cancellationToken);

    /// <summary>Says whether the connection has a backup, and where its programs are.</summary>
    Task<Result<BackupSupportDto>> DescribeAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Remembers the folder of the programs of the connection's family.</summary>
    Task<Result<Unit>> SetToolFolderAsync(Guid sessionId, string folder, CancellationToken cancellationToken);

    /// <summary>
    /// Downloads the programs the connection of the session needs (the user confirmed it on the screen) and audits it
    /// as <c>tools.download</c>.
    /// </summary>
    Task<Result<Unit>> DownloadToolsAsync(Guid sessionId, IProgress<long>? progress, CancellationToken cancellationToken);
}
