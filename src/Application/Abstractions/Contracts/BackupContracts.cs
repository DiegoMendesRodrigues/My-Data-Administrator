using MyDataAdministrator.Application.Contracts.Queries;

namespace MyDataAdministrator.Application.Contracts.Backup;

/// <summary>Kinds of operation.</summary>
public static class BackupKinds
{
    /// <summary>Writes a copy.</summary>
    public const string Backup = "backup";

    /// <summary>Replaces the database with a copy.</summary>
    public const string Restore = "restore";
}

/// <summary>Asks what a backup or restore would send to the server.</summary>
/// <param name="SessionId">The application session.</param>
/// <param name="Kind"><see cref="BackupKinds"/>.</param>
/// <param name="Path">File or folder.</param>
public sealed record BackupPreviewRequest(Guid SessionId, string Kind, string Path);

/// <summary>What would be sent, in order, and what to know before.</summary>
/// <param name="Steps">The commands, in order.</param>
/// <param name="PathIsOnServer">Whether the path is on the machine of the server.</param>
/// <param name="Destructive">Whether it replaces data (a restore).</param>
public sealed record BackupPreviewDto(IReadOnlyList<string> Steps, bool PathIsOnServer, bool Destructive);

/// <summary>Runs a backup or restore; the first call returns the confirmation to show.</summary>
/// <param name="SessionId">The application session.</param>
/// <param name="Kind"><see cref="BackupKinds"/>.</param>
/// <param name="Path">File or folder.</param>
/// <param name="ConfirmationToken">Token of the confirmation, on the second call.</param>
public sealed record BackupRequest(Guid SessionId, string Kind, string Path, string? ConfirmationToken);

/// <summary>The result of a backup or restore.</summary>
/// <param name="Done">Whether the server did it (and the check passed).</param>
/// <param name="ErrorCode">Failure code.</param>
/// <param name="Message">Failure message.</param>
/// <param name="Verified">Whether the file was checked after the backup; <c>null</c> when there is no check.</param>
/// <param name="Confirmation">What to confirm, when nothing ran yet.</param>
public sealed record BackupResultDto(bool Done, string? ErrorCode, string? Message, bool? Verified, ConfirmationRequestDto? Confirmation);

/// <summary>A run in the history.</summary>
/// <param name="ConnectionId">The connection.</param>
/// <param name="Kind"><see cref="BackupKinds"/>.</param>
/// <param name="Path">The path.</param>
/// <param name="Outcome"><c>succeeded</c>, <c>failed</c> or <c>cancelled</c>.</param>
/// <param name="Verified">The check result, if any.</param>
/// <param name="ErrorCode">Failure code.</param>
/// <param name="StartedAtUtc">When it started.</param>
/// <param name="DurationMilliseconds">How long it took.</param>
public sealed record BackupRunDto(Guid ConnectionId, string Kind, string Path, string Outcome, bool? Verified, string? ErrorCode, DateTimeOffset StartedAtUtc, long DurationMilliseconds);

/// <summary>A package of backup programs that can be downloaded.</summary>
/// <param name="Id">Identifier in the catalog.</param>
/// <param name="Product">Name of the vendor's product.</param>
/// <param name="Version">Version.</param>
/// <param name="Source">Host it comes from.</param>
/// <param name="Bytes">Size of the download.</param>
/// <param name="License">License of the programs.</param>
/// <param name="Sha">Hash the download must have.</param>
public sealed record ToolPackageInfo(string Id, string Product, string Version, string Source, long Bytes, string License, string Sha);

/// <summary>What the connection of a session can do about backup.</summary>
/// <param name="Supported">Whether there is a backup.</param>
/// <param name="CanRestore">Whether a restore is offered.</param>
/// <param name="PathIsFolder">Whether the path is a folder.</param>
/// <param name="PathIsOnServer">Whether the path is on the machine of the server.</param>
/// <param name="ConnectorId">Identifier of the connector.</param>
/// <param name="ConnectorName">Name of the connector.</param>
/// <param name="Tools">Programs needed, empty when the server does the backup.</param>
/// <param name="ToolPath">The program found, or <c>null</c>.</param>
/// <param name="Download">The package that would bring the program, when it is missing and there is one.</param>
public sealed record BackupSupportDto(
    bool Supported, bool CanRestore, bool PathIsFolder, bool PathIsOnServer, string ConnectorId, string ConnectorName,
    IReadOnlyList<string> Tools, string? ToolPath, ToolPackageInfo? Download = null);
