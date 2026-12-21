using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Domain.Migration;

namespace MyDataAdministrator.Application.Schema;

/// <summary>Keeps the history of synchronizations (ADR-MDA-026). A failure to write never changes the outcome of the run.</summary>
internal sealed partial class MigrationRecorder(IMigrationHistoryRepository history, TimeProvider timeProvider, ILogger<MigrationRecorder> logger)
{
    /// <summary>Runs older than this are removed.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(365);

    /// <summary>Only this many of the newest runs are kept.</summary>
    public const int MaxEntries = 500;

    /// <summary>Adds the run and applies the retention.</summary>
    public async Task RecordAsync(MigrationRun run)
    {
        try
        {
            var added = await history.AddAsync(run, CancellationToken.None);
            if (added.IsFailure)
            {
                LogWriteFailed(logger, added.Error.Code);
                return;
            }

            _ = await history.PurgeAsync(timeProvider.GetUtcNow() - Retention, MaxEntries, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogWriteFailed(logger, ex.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The history of schema synchronizations could not be written ({Code}).")]
    private static partial void LogWriteFailed(ILogger logger, string code);
}
