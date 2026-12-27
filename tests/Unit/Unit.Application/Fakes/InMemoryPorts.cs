using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.History;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.Application.Transactions;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Editor;
using MyDataAdministrator.Domain.Queries;
using MyDataAdministrator.Engines.Security;
using MyDataAdministrator.Engines.Sql;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.UnitTests.Application.Fakes;

internal sealed class InMemoryConnectionProfileRepository : IConnectionProfileRepository
{
    public Dictionary<ConnectionId, ConnectionProfile> Items { get; } = [];

    public Error? FailAddWith { get; set; }

    public Task<Result<ConnectionProfile>> GetAsync(ConnectionId id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.TryGetValue(id, out var profile)
            ? Result<ConnectionProfile>.Success(profile)
            : Result<ConnectionProfile>.Failure(Error.NotFound("connection.not_found", "Not found.")));

    public Task<Result<IReadOnlyList<ConnectionProfile>>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<ConnectionProfile>>.Success(Items.Values.ToArray()));

    public Task<Result<Unit>> AddAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        if (FailAddWith is not null)
        {
            return Task.FromResult(Result.Failure(FailAddWith));
        }

        Items.Add(profile.Id, profile);
        return Task.FromResult(Result.Success());
    }

    public Error? FailUpdateWith { get; set; }

    public int UpdateCount { get; private set; }

    public Task<Result<Unit>> UpdateAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        if (FailUpdateWith is not null)
        {
            return Task.FromResult(Result.Failure(FailUpdateWith));
        }

        if (!Items.ContainsKey(profile.Id))
        {
            return Task.FromResult(Result.Failure(Error.NotFound("connection.not_found", "Not found.")));
        }

        UpdateCount++;
        Items[profile.Id] = profile;
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> DeleteAsync(ConnectionId id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Remove(id) ? Result.Success() : Result.Failure(Error.NotFound("connection.not_found", "Not found.")));
}

internal sealed class InMemorySecretStore : ISecretStore
{
    public Dictionary<SecretReference, string> Secrets { get; } = [];

    public List<SecretLease> IssuedLeases { get; } = [];

    public Error? FailStoreWith { get; set; }

    public Task<Result<SecretReference>> StoreAsync(ReadOnlyMemory<char> secret, CancellationToken cancellationToken)
    {
        if (FailStoreWith is not null)
        {
            return Task.FromResult(Result<SecretReference>.Failure(FailStoreWith));
        }

        var reference = new SecretReference("memory", Guid.NewGuid().ToString());
        Secrets[reference] = new string(secret.Span);
        return Task.FromResult(Result<SecretReference>.Success(reference));
    }

    public Task<Result<SecretLease>> AcquireAsync(SecretReference reference, CancellationToken cancellationToken)
    {
        if (!Secrets.TryGetValue(reference, out var value))
        {
            return Task.FromResult(Result<SecretLease>.Failure(Error.NotFound("secret.not_found", "Missing.")));
        }

        var lease = new SecretLease(value.ToCharArray());
        IssuedLeases.Add(lease);
        return Task.FromResult(Result<SecretLease>.Success(lease));
    }

    public Task<Result<Unit>> DeleteAsync(SecretReference reference, CancellationToken cancellationToken)
    {
        Secrets.Remove(reference);
        return Task.FromResult(Result.Success());
    }
}

internal sealed class FixedStatementClassifier : IStatementClassifier
{
    public StatementIntent Intent { get; set; } = StatementIntent.Read;

    public StatementIntent Classify(string connectorId, string commandText) => Intent;
}

internal sealed class InMemoryQueryHistoryRepository : IQueryHistoryRepository
{
    public List<QueryHistoryEntry> Items { get; } = [];

    public Error? FailAddWith { get; set; }

    public Task<Result<Unit>> AddAsync(QueryHistoryEntry entry, CancellationToken cancellationToken)
    {
        if (FailAddWith is not null)
        {
            return Task.FromResult(Result.Failure(FailAddWith));
        }

        Items.Add(entry);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<int>> CountAsync(ConnectionId? connectionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<int>.Success(Items.Count(e => connectionId is null || e.ConnectionId == connectionId)));

    public Task<Result<IReadOnlyList<QueryHistoryEntry>>> ListAsync(
        ConnectionId? connectionId, int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<QueryHistoryEntry>>.Success(Items
            .Where(e => connectionId is null || e.ConnectionId == connectionId)
            .OrderByDescending(e => e.ExecutedAtUtc).Skip(skip).Take(take).ToArray()));

    public Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.RemoveAll(e => e.Id == id) > 0
            ? Result.Success()
            : Result.Failure(Error.NotFound("history.entry_not_found", "Not found.")));

    public Task<Result<int>> ClearAsync(ConnectionId? connectionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<int>.Success(Items.RemoveAll(e => connectionId is null || e.ConnectionId == connectionId)));

    public Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken)
    {
        var removed = Items.RemoveAll(e => e.ExecutedAtUtc < olderThanUtc);
        var extra = Items.OrderByDescending(e => e.ExecutedAtUtc).Skip(maxEntries).ToArray();
        foreach (var entry in extra)
        {
            Items.Remove(entry);
        }

        return Task.FromResult(Result<int>.Success(removed + extra.Length));
    }
}

internal sealed class InMemoryEditorDraftRepository : IEditorDraftRepository
{
    public List<EditorDraft> Items { get; } = [];

    // The database each draft was saved in; the connection's own when absent.
    private readonly Dictionary<Guid, string> _databases = [];

    public Task<Result<IReadOnlyList<EditorDraft>>> ListAsync(ConnectionId connectionId, string? database, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<EditorDraft>>.Success(
            Items.Where(d => d.ConnectionId == connectionId && _databases.GetValueOrDefault(d.Id) == database).OrderBy(d => d.Order).ToArray()));

    public Task<Result<Unit>> ReplaceAsync(
        ConnectionId connectionId, string? database, IReadOnlyList<EditorDraft> drafts, CancellationToken cancellationToken)
    {
        Items.RemoveAll(d => d.ConnectionId == connectionId && _databases.GetValueOrDefault(d.Id) == database);
        Items.AddRange(drafts);
        foreach (var draft in drafts.Where(_ => database is not null))
        {
            _databases[draft.Id] = database!;
        }

        return Task.FromResult(Result.Success());
    }
}

internal sealed class InMemoryAuditRepository : IAuditRepository
{
    public List<AuditEvent> Items { get; } = [];

    public Error? FailAddWith { get; set; }

    public Task<Result<Unit>> AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        if (FailAddWith is not null)
        {
            return Task.FromResult(Result.Failure(FailAddWith));
        }

        Items.Add(auditEvent);
        return Task.FromResult(Result.Success());
    }

    public async Task<Result<int>> CountAsync(
        ConnectionId? connectionId, AuditOutcome? outcome, string? operationPrefix, CancellationToken cancellationToken) =>
        (await ListAsync(connectionId, outcome, operationPrefix, 0, int.MaxValue, cancellationToken)).Value.Count;

    public Task<Result<IReadOnlyList<AuditEvent>>> ListAsync(
        ConnectionId? connectionId, AuditOutcome? outcome, string? operationPrefix, int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<AuditEvent>>.Success(
            Items.Where(e => (connectionId is null || e.ConnectionId == connectionId)
                    && (outcome is null || e.Outcome == outcome)
                    && (string.IsNullOrEmpty(operationPrefix) || e.Operation.StartsWith(operationPrefix, StringComparison.Ordinal)))
                .OrderByDescending(e => e.OccurredAtUtc).Skip(skip).Take(take).ToArray()));

    public Task<Result<int>> ClearAsync(ConnectionId? connectionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<int>.Success(Items.RemoveAll(e => connectionId is null || e.ConnectionId == connectionId)));

    public Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken)
    {
        var removed = Items.RemoveAll(e => e.OccurredAtUtc < olderThanUtc);
        var extra = Items.OrderByDescending(e => e.OccurredAtUtc).Skip(maxEntries).ToArray();
        foreach (var e in extra)
        {
            Items.Remove(e);
        }

        return Task.FromResult(Result<int>.Success(removed + extra.Length));
    }
}

/// <summary>Builds the use case with the real Security Engine and in-memory audit storage.</summary>
internal static class QueryUseCaseFactory
{
    public static ServiceProvider NewSecurity(TimeProvider time) =>
        new ServiceCollection().AddSingleton(time).AddMdaSecurity().BuildServiceProvider();

    public static ExecuteQueryUseCase Create(
        ISessionManager sessions,
        IStatementClassifier classifier,
        QueryExecutionLimits limits,
        TimeProvider time,
        QueryHistoryRecorder history,
        IServiceProvider security,
        InMemoryAuditRepository audit,
        InMemoryPreferenceRepository preferences)
    {
        var recorder = new AuditRecorder(audit, new AuditSettingsStore(preferences), new AuditInsertCounter(), time, NullLogger<AuditRecorder>.Instance);
        var evaluator = security.GetRequiredService<IRiskEvaluator>();
        return new(
            sessions, classifier, SqlEngine.Splitter, SqlEngine.Dialects, limits, time, history,
            SqlEngine.RiskAnalyzer, evaluator, security.GetRequiredService<IConfirmationTokens>(), recorder, SqlEngine.Parameters,
            SqlEngine.Transactions, new TransactionAudit(recorder, evaluator, SqlEngine.RiskAnalyzer), NullLogger<ExecuteQueryUseCase>.Instance);
    }
}

internal sealed class InMemoryPreferenceRepository : IPreferenceRepository
{
    public Dictionary<string, string> Values { get; } = [];

    public Task<Result<string?>> GetAsync(string key, CancellationToken cancellationToken) =>
        Task.FromResult(Result<string?>.Success(Values.GetValueOrDefault(key)));

    public Task<Result<Unit>> SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        Values[key] = value;
        return Task.FromResult(Result.Success());
    }
}

/// <summary>The real SQL engine ports (splitter, dialects, credential detector), resolved through <c>AddMdaSql()</c>.</summary>
internal static class SqlEngine
{
    private static readonly ServiceProvider Provider = new ServiceCollection().AddMdaSql().BuildServiceProvider();

    public static ITransactionControlDetector Transactions { get; } = Provider.GetRequiredService<ITransactionControlDetector>();

    public static ISqlParameterService Parameters => Provider.GetRequiredService<ISqlParameterService>();

    public static IStatementSplitter Splitter => Provider.GetRequiredService<IStatementSplitter>();

    public static ISqlDialectRegistry Dialects => Provider.GetRequiredService<ISqlDialectRegistry>();

    public static ISqlCredentialDetector Detector => Provider.GetRequiredService<ISqlCredentialDetector>();

    public static IStatementClassifier Classifier => Provider.GetRequiredService<IStatementClassifier>();

    public static IStatementRiskAnalyzer RiskAnalyzer => Provider.GetRequiredService<IStatementRiskAnalyzer>();
}

internal sealed class InMemoryMigrationHistory : MyDataAdministrator.Application.Abstractions.Persistence.IMigrationHistoryRepository
{
    public List<MyDataAdministrator.Domain.Migration.MigrationRun> Items { get; } = [];

    public Task<Result<Unit>> AddAsync(MyDataAdministrator.Domain.Migration.MigrationRun run, CancellationToken cancellationToken)
    {
        Items.Add(run);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<IReadOnlyList<MyDataAdministrator.Domain.Migration.MigrationRun>>> ListAsync(ConnectionId? connectionId, int take, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<MyDataAdministrator.Domain.Migration.MigrationRun>>.Success(
            Items.Where(r => connectionId is null || r.ConnectionId == connectionId).OrderByDescending(r => r.StartedAtUtc).Take(take).ToArray()));

    public Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken)
    {
        var removed = Items.RemoveAll(r => r.StartedAtUtc < olderThanUtc);
        var extra = Items.OrderByDescending(r => r.StartedAtUtc).Skip(maxEntries).ToArray();
        foreach (var run in extra)
        {
            Items.Remove(run);
        }

        return Task.FromResult(Result<int>.Success(removed + extra.Length));
    }
}
