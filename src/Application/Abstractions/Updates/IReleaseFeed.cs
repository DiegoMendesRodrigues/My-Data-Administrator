using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Updates;

/// <summary>Where the current version of the application is published (ADR-MDA-007, option E1). Only reads, without any account.</summary>
public interface IReleaseFeed
{
    /// <summary>The current version, such as <c>0.9.0</c>.</summary>
    Task<Result<string>> GetLatestVersionAsync(CancellationToken cancellationToken);
}
