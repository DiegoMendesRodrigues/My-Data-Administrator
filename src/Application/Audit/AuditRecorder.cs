using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Audit;

/// <summary>Counts recorded events across scopes so retention also runs every few inserts.</summary>
internal sealed class AuditInsertCounter
{
    internal const int PurgeEvery = 50;

    private int _count;

    /// <summary>Counts one insert; true on every <see cref="PurgeEvery"/>th.</summary>
    public bool CountAndShouldPurge() => Interlocked.Increment(ref _count) % PurgeEvery == 0;
}

/// <summary>What the recorder is told about one operation (ADR-MDA-016): facts only, never the text.</summary>
/// <param name="Context">Connection facts.</param>
/// <param name="OperationId">Correlation with the logs and the history.</param>
/// <param name="Intent">What the command does.</param>
/// <param name="Assessment">What the Security Engine decided.</param>
/// <param name="Confirmed">Whether the user confirmed it.</param>
/// <param name="SqlHash">SHA-256 of the text.</param>
/// <param name="StatementCount">Number of statements.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="ErrorCode">Error code, on failure.</param>
/// <param name="Operation">What was done: <c>query.execute</c> or <c>data.edit</c>.</param>
internal sealed record AuditEntry(
    ConnectionContext Context,
    Guid OperationId,
    StatementIntent Intent,
    RiskAssessment Assessment,
    bool Confirmed,
    string SqlHash,
    int StatementCount,
    AuditOutcome Outcome,
    string? ErrorCode,
    string Operation = "query.execute");

/// <summary>
/// Writes the audit trail (ADR-MDA-016). Reads are not audited; neither text nor values are ever stored, and a
/// failure to record is logged and never changes the operation's result.
/// </summary>
internal sealed partial class AuditRecorder(
    IAuditRepository audit,
    AuditSettingsStore settingsStore,
    AuditInsertCounter counter,
    TimeProvider timeProvider,
    ILogger<AuditRecorder> logger)
{
    /// <summary>Whether an operation with this intent and decision belongs in the trail.</summary>
    public static bool ShouldAudit(StatementIntent intent, RiskAssessment assessment) =>
        intent != StatementIntent.Read || assessment.Decision != RiskDecision.Allow;

    /// <summary>
    /// Records a change on a service outside any database connection (ADR-MDA-105): only the operation and how it ended,
    /// never the name of what was changed.
    /// </summary>
    public async Task RecordRemoteAsync(string operation, AuditOutcome outcome, string? errorCode, string service = "github.com")
    {
        try
        {
            var settings = await settingsStore.LoadAsync(CancellationToken.None);
            if (!settings.Enabled)
            {
                return;
            }

            var details = JsonSerializer.Serialize(new Dictionary<string, object?> { ["service"] = service, ["errorCode"] = errorCode });
            var added = await audit.AddAsync(
                new AuditEvent(Guid.NewGuid(), null, operation, null, outcome, timeProvider.GetUtcNow(), Guid.NewGuid(), details),
                CancellationToken.None);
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
#pragma warning disable CA1031 // Auditing never changes the outcome of the operation.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogWriteFailed(logger, ex.GetType().Name);
        }
    }

    /// <summary>Records an operation refused by the Security Engine or by a read-only connection.</summary>
    public Task RecordBlockedAsync(
        ConnectionContext context, StatementIntent intent, RiskAssessment assessment, string sqlHash, int statementCount, string operation) =>
        RecordAsync(new AuditEntry(
            context, Guid.NewGuid(), intent, assessment, false, sqlHash, statementCount,
            AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, operation));

    /// <summary>Records an operation, when auditing is on.</summary>
    public async Task RecordAsync(AuditEntry entry)
    {
        try
        {
            var settings = await settingsStore.LoadAsync(CancellationToken.None);
            if (!settings.Enabled)
            {
                return;
            }

            var details = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["connector"] = entry.Context.ConnectorId.Value,
                ["environment"] = entry.Context.Environment.ToString(),
                ["database"] = entry.Context.DatabaseOrCatalog,
                ["intent"] = entry.Intent.ToString(),
                ["decision"] = entry.Assessment.Decision.ToString(),
                ["reason"] = entry.Assessment.Reason,
                ["confirmed"] = entry.Confirmed,
                ["sqlHash"] = entry.SqlHash,
                ["statements"] = entry.StatementCount,
                ["errorCode"] = entry.ErrorCode,
            });

            var added = await audit.AddAsync(
                new AuditEvent(
                    Guid.NewGuid(), entry.Context.ConnectionId, entry.Operation, entry.Assessment.Target, entry.Outcome,
                    timeProvider.GetUtcNow(), entry.OperationId, details),
                CancellationToken.None);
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

    /// <summary>Applies the retention of <paramref name="settings"/>. Returns the number of events removed.</summary>
    public async Task<int> PurgeAsync(AuditSettings settings)
    {
        var cutoff = timeProvider.GetUtcNow().AddDays(-settings.RetentionDays);
        var purged = await audit.PurgeAsync(cutoff, settings.MaxEntries, CancellationToken.None);
        if (purged.IsFailure)
        {
            LogWriteFailed(logger, purged.Error.Code);
            return 0;
        }

        return purged.Value;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The audit trail could not be updated ({Reason}); the operation is not affected")]
    private static partial void LogWriteFailed(ILogger logger, string reason);
}
