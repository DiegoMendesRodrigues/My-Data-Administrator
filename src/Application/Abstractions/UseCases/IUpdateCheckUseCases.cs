using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>The optional notice of a new version (ADR-MDA-007): off by default; nothing is downloaded or installed.</summary>
public interface IUpdateCheckUseCases
{
    /// <summary>Whether the application looks for a new version on its own.</summary>
    Task<Result<bool>> GetEnabledAsync(CancellationToken cancellationToken);

    /// <summary>Turns the automatic check on or off.</summary>
    Task<Result<Unit>> SetEnabledAsync(bool enabled, CancellationToken cancellationToken);

    /// <summary>
    /// The version of a release newer than <paramref name="currentVersion"/>; null when there is none. An automatic check does
    /// nothing unless it was turned on, and asks at most once a day.
    /// </summary>
    Task<Result<string?>> FindNewerAsync(string currentVersion, bool automatic, CancellationToken cancellationToken);
}
