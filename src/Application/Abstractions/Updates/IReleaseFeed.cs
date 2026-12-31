using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Updates;

/// <summary>Where the published releases of the application are read (ADR-MDA-007, option E1). Only reads, without any account.</summary>
public interface IReleaseFeed
{
    /// <summary>The tag of the latest release; null when there is no release yet.</summary>
    Task<Result<string?>> GetLatestTagAsync(CancellationToken cancellationToken);
}
