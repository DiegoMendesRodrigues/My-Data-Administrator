using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Collects and shows the server's counters over time (RF-MDA-051, ADR-MDA-043).</summary>
public interface IMetricsUseCases
{
    /// <summary>Reads the counters of the session's server and stores the samples. Returns how many were stored.</summary>
    Task<Result<int>> CollectAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>The series of the session's connection in the last <paramref name="window"/>.</summary>
    Task<Result<MetricsReportDto>> GetReportAsync(Guid sessionId, TimeSpan window, CancellationToken cancellationToken);

    /// <summary>Applies the retention (7 days, 250,000 samples). Returns how many samples were removed.</summary>
    Task<Result<int>> PurgeAsync(CancellationToken cancellationToken);
}

/// <summary>The loop that collects metrics from every open session while the application runs.</summary>
public interface IMetricsCollectionLoop
{
    /// <summary>Runs until <paramref name="cancellationToken"/> is cancelled; a failure of one session never stops the others.</summary>
    Task RunAsync(CancellationToken cancellationToken);
}
