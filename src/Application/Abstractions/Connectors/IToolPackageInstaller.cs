using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// Downloads the backup programs of the database vendors from a fixed catalog (ADR-MDA-061): only on the user's request, from the
/// vendor's address, checked against the pinned size and hash, and kept in the application's data folder.
/// </summary>
public interface IToolPackageInstaller
{
    /// <summary>The package that has one of <paramref name="tools"/> for this system, or <c>null</c> when there is none.</summary>
    ToolPackageInfo? ForTools(IReadOnlyList<string> tools);

    /// <summary>Downloads, checks and unpacks a package; <paramref name="progress"/> receives the bytes received so far.</summary>
    Task<Result<Unit>> InstallAsync(string packageId, IProgress<long>? progress, CancellationToken cancellationToken);
}
