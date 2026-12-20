using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Sql;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Queries;

namespace MyDataAdministrator.Application.History;

/// <summary>Counts recorded entries across scopes so retention also runs every few inserts.</summary>
internal sealed class QueryHistoryInsertCounter
{
    internal const int PurgeEvery = 50;

    private int _count;

    /// <summary>Counts one insert; true on every <see cref="PurgeEvery"/>th.</summary>
    public bool CountAndShouldPurge() => Interlocked.Increment(ref _count) % PurgeEvery == 0;
}

/// <summary>
/// Writes one history entry per execution (ADR-MDA-006). Never fails the caller: a storage
/// problem is logged as a warning and the query result stands. The command text is never logged.
/// </summary>
internal sealed partial class QueryHistoryRecorder(
    IQueryHistoryRepository history,
    QueryHistorySettingsStore settingsStore,
    QueryHistoryInsertCounter counter,
    TimeProvider timeProvider,
    ILogger<QueryHistoryRecorder> logger)
{
    /// <summary>Largest text kept (256 KiB, in UTF-16 characters).</summary>
    internal const int MaxTextLength = 256 * 1024;

    /// <summary>Records an execution.</summary>
    public async Task RecordAsync(
        ConnectionId connectionId,
        string connectorId,
        string sql,
        QueryOutcome outcome,
        long durationMilliseconds,
        long? rowsAffected,
        string? errorCode)
    {
        try
        {
            var settings = await settingsStore.LoadAsync(CancellationToken.None);
            if (settings.Mode == QueryHistoryMode.Off)
            {
                return;
            }

            var keepText = settings.Mode == QueryHistoryMode.Full && !CredentialStatementDetector.MayContainCredentials(sql);
            var truncated = keepText && sql.Length > MaxTextLength;
            var entry = new QueryHistoryEntry(
                Guid.NewGuid(),
                connectionId,
                connectorId,
                keepText ? (truncated ? sql[..MaxTextLength] : sql) : null,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql))),
                truncated,
                CountStatements(sql),
                outcome,
                durationMilliseconds,
                rowsAffected,
                errorCode,
                timeProvider.GetUtcNow());

            var added = await history.AddAsync(entry, CancellationToken.None);
            if (added.IsFailure)
            {
                LogWriteFailed(logger, added.Error.Code);
                return;
            }

            if (counter.CountAndShouldPurge())
            {
                await PurgeAsync(settings);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogWriteFailed(logger, ex.GetType().Name);
        }
    }

    /// <summary>Applies the retention of <paramref name="settings"/>. Returns the number of entries removed.</summary>
    public async Task<int> PurgeAsync(QueryHistorySettings settings)
    {
        var cutoff = timeProvider.GetUtcNow().AddDays(-settings.RetentionDays);
        var purged = await history.PurgeAsync(cutoff, settings.MaxEntries, CancellationToken.None);
        if (purged.IsFailure)
        {
            LogWriteFailed(logger, purged.Error.Code);
            return 0;
        }

        return purged.Value;
    }

    private static int CountStatements(string sql) =>
        SqlTokenizer.TryTokenize(sql, out var statements) ? Math.Max(1, statements.Count) : 1;

    [LoggerMessage(Level = LogLevel.Warning, Message = "The SQL history could not be updated ({Reason}); the query is not affected")]
    private static partial void LogWriteFailed(ILogger logger, string reason);
}
