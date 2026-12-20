using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.History;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.History;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.Application.Sql;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Queries;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>SQL history (RF-MDA-025, CA-MDA-010, ADR-MDA-006).</summary>
public sealed class QueryHistoryTests
{
    private static readonly CapabilityDescriptor CanExecute = new(CapabilityKeys.QueryExecute, CapabilityState.Complete);

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FixedStatementClassifier _classifier = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryQueryHistoryRepository _history = new();
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly QueryHistoryInsertCounter _counter = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private QueryHistorySettingsStore Store() => new(_preferences);

    private QueryHistoryRecorder Recorder() =>
        new(_history, Store(), _counter, _time, NullLogger<QueryHistoryRecorder>.Instance);

    private ExecuteQueryUseCase QueryUseCase() =>
        new(_sessions, _classifier, new QueryExecutionLimits(), _time, Recorder(),
            NullLogger<ExecuteQueryUseCase>.Instance);

    private QueryHistoryUseCases HistoryUseCases() => new(_history, Store(), Recorder());

    private (Guid SessionId, ConnectionId ConnectionId) OpenSession(bool readOnly = false)
    {
        var connectionId = ConnectionId.New();
        var handle = _sessions.AddFor(connectionId, _connector, readOnly, CanExecute);
        return (handle.Session.Descriptor.SessionId.Value, connectionId);
    }

    private static QueryExecutionRequest Request(Guid sessionId, string sql) =>
        new(sessionId, sql, QueryExecutionMode.Script, null, new Dictionary<string, object?>());

    private void SetMode(QueryHistoryMode mode) => _preferences.Values[QueryHistorySettingsStore.ModeKey] = mode.ToString();

    [Fact]
    public async Task Execute_Success_RecordsTextHashAndMetadata()
    {
        var (session, connection) = OpenSession();

        await QueryUseCase().ExecuteAsync(Request(session, "select 1; select 2"), null, Ct);

        var entry = Assert.Single(_history.Items);
        Assert.Equal(connection, entry.ConnectionId);
        Assert.Equal("fake", entry.ConnectorId);
        Assert.Equal("select 1; select 2", entry.SqlText);
        Assert.Equal(64, entry.SqlHash.Length);
        Assert.False(entry.TextTruncated);
        Assert.Equal(2, entry.StatementCount);
        Assert.Equal(QueryOutcome.Succeeded, entry.Outcome);
        Assert.Equal(_time.GetUtcNow(), entry.ExecutedAtUtc);
    }

    [Fact]
    public async Task Execute_ServerError_RecordsFailedWithCode()
    {
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Failure(
            Error.Validation("sql.syntax", "Bad syntax.")));
        var (session, _) = OpenSession();

        await QueryUseCase().ExecuteAsync(Request(session, "selec 1"), null, Ct);

        var entry = Assert.Single(_history.Items);
        Assert.Equal(QueryOutcome.Failed, entry.Outcome);
        Assert.Equal("sql.syntax", entry.ErrorCode);
    }

    [Fact]
    public async Task Execute_Cancelled_RecordsCancelled()
    {
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Cancelled());
        var (session, _) = OpenSession();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        var result = await QueryUseCase().ExecuteAsync(Request(session, "select 1"), null, source.Token);

        Assert.True(result.IsCancelled);
        Assert.Equal(QueryOutcome.Cancelled, Assert.Single(_history.Items).Outcome);
    }

    [Fact]
    public async Task Execute_BlockedByReadOnlyProfile_RecordsBlockedAndNeverRuns()
    {
        _classifier.Intent = StatementIntent.Write;
        var (session, _) = OpenSession(readOnly: true);

        var result = await QueryUseCase().ExecuteAsync(Request(session, "delete from t"), null, Ct);

        Assert.Equal("query.read_only_violation", result.Error!.Code);
        Assert.Null(_connector.LastCommand);
        var entry = Assert.Single(_history.Items);
        Assert.Equal(QueryOutcome.Blocked, entry.Outcome);
        Assert.Equal("delete from t", entry.SqlText);
    }

    [Fact]
    public async Task Execute_InvalidRequest_IsNotRecorded()
    {
        var (session, _) = OpenSession();

        await QueryUseCase().ExecuteAsync(Request(session, "   "), null, Ct);
        await QueryUseCase().ExecuteAsync(Request(Guid.NewGuid(), "select 1"), null, Ct);

        Assert.Empty(_history.Items);
    }

    [Fact]
    public async Task Execute_ModeOff_RecordsNothing()
    {
        SetMode(QueryHistoryMode.Off);
        var (session, _) = OpenSession();

        await QueryUseCase().ExecuteAsync(Request(session, "select 1"), null, Ct);

        Assert.Empty(_history.Items);
    }

    [Fact]
    public async Task Execute_ModeMetadataOnly_KeepsHashButNoText()
    {
        SetMode(QueryHistoryMode.MetadataOnly);
        var (session, _) = OpenSession();

        await QueryUseCase().ExecuteAsync(Request(session, "select 1"), null, Ct);

        var entry = Assert.Single(_history.Items);
        Assert.Null(entry.SqlText);
        Assert.Equal(64, entry.SqlHash.Length);
    }

    [Fact]
    public async Task Execute_CommandWithCredentials_KeepsNoTextEvenInFullMode()
    {
        var (session, _) = OpenSession();

        await QueryUseCase().ExecuteAsync(Request(session, "create user ana identified by 'hunter2'"), null, Ct);

        var entry = Assert.Single(_history.Items);
        Assert.Null(entry.SqlText);
        Assert.Equal(64, entry.SqlHash.Length);
        Assert.Equal(QueryOutcome.Succeeded, entry.Outcome);
    }

    [Fact]
    public async Task Execute_TextOverLimit_IsTruncatedButHashCoversTheWholeText()
    {
        var sql = "select '" + new string('a', QueryHistoryRecorder.MaxTextLength + 100) + "'";
        var (session, _) = OpenSession();

        await new ExecuteQueryUseCase(
            _sessions, _classifier, new QueryExecutionLimits { MaxSqlLength = int.MaxValue }, _time, Recorder(),
            NullLogger<ExecuteQueryUseCase>.Instance).ExecuteAsync(Request(session, sql), null, Ct);

        var entry = Assert.Single(_history.Items);
        Assert.True(entry.TextTruncated);
        Assert.Equal(QueryHistoryRecorder.MaxTextLength, entry.SqlText!.Length);
        var shorter = (await RecordAsync(sql[..QueryHistoryRecorder.MaxTextLength])).SqlHash;
        Assert.NotEqual(shorter, entry.SqlHash);
    }

    [Fact]
    public async Task Execute_HistoryWriteFailure_DoesNotFailTheQuery()
    {
        _history.FailAddWith = new Error("storage.write_failed", "Disk full.", ErrorCategory.LocalStorage);
        var (session, _) = OpenSession();

        var result = await QueryUseCase().ExecuteAsync(Request(session, "select 1"), null, Ct);

        Assert.True(result.Value.Succeeded);
        Assert.Empty(_history.Items);
    }

    [Fact]
    public async Task Execute_EveryFiftiethInsert_AppliesRetention()
    {
        _time.Advance(TimeSpan.FromDays(200));
        var old = new QueryHistoryEntry(
            Guid.NewGuid(), null, "fake", "select 0", "H", false, 1, QueryOutcome.Succeeded, 1, null, null,
            _time.GetUtcNow().AddDays(-120));
        _history.Items.Add(old);
        var (session, _) = OpenSession();

        for (var i = 0; i < QueryHistoryInsertCounter.PurgeEvery; i++)
        {
            await QueryUseCase().ExecuteAsync(Request(session, "select 1"), null, Ct);
        }

        Assert.DoesNotContain(old, _history.Items);
        Assert.Equal(QueryHistoryInsertCounter.PurgeEvery, _history.Items.Count);
    }

    [Fact]
    public async Task Retention_RemovesByAgeThenByCount()
    {
        var now = _time.GetUtcNow();
        _history.Items.AddRange(
            Enumerable.Range(0, 5).Select(i => Entry(now.AddDays(-i))).Append(Entry(now.AddDays(-100))));
        _preferences.Values[QueryHistorySettingsStore.MaxEntriesKey] = "100";

        var purgedByAge = (await HistoryUseCases().PurgeAsync(Ct)).Value;
        Assert.Equal(1, purgedByAge);
        Assert.Equal(5, _history.Items.Count);

        var purgedByCount = await Recorder().PurgeAsync(new QueryHistorySettings(QueryHistoryMode.Full, 90, 3));
        Assert.Equal(2, purgedByCount);
        Assert.Equal(3, _history.Items.Count);
    }

    [Fact]
    public async Task Settings_DefaultToAdr006Values()
    {
        var settings = (await HistoryUseCases().GetSettingsAsync(Ct)).Value;

        Assert.Equal(new QueryHistorySettingsDto("Full", 90, 10_000), settings);
    }

    [Fact]
    public async Task Settings_SaveRoundTripsAndAppliesRetention()
    {
        _history.Items.Add(Entry(_time.GetUtcNow().AddDays(-10)));
        var useCases = HistoryUseCases();

        var saved = await useCases.SaveSettingsAsync(new QueryHistorySettingsDto("MetadataOnly", 7, 500), Ct);

        Assert.True(saved.IsSuccess);
        Assert.Equal(new QueryHistorySettingsDto("MetadataOnly", 7, 500), (await useCases.GetSettingsAsync(Ct)).Value);
        Assert.Empty(_history.Items);
    }

    [Theory]
    [InlineData("Verbose", 90, 1000, "history.mode_invalid")]
    [InlineData("Full", 0, 1000, "history.settings_out_of_range")]
    [InlineData("Full", 4000, 1000, "history.settings_out_of_range")]
    [InlineData("Full", 90, 99, "history.settings_out_of_range")]
    [InlineData("Full", 90, 2_000_000, "history.settings_out_of_range")]
    public async Task Settings_RejectInvalidValues(string mode, int days, int max, string code)
    {
        var saved = await HistoryUseCases().SaveSettingsAsync(new QueryHistorySettingsDto(mode, days, max), Ct);

        Assert.Equal(code, saved.Error!.Code);
        Assert.Empty(_preferences.Values);
    }

    [Fact]
    public async Task Settings_InvalidStoredValues_FallBackToDefaults()
    {
        _preferences.Values[QueryHistorySettingsStore.ModeKey] = "Nonsense";
        _preferences.Values[QueryHistorySettingsStore.RetentionDaysKey] = "-5";

        Assert.Equal(QueryHistorySettings.Default, await Store().LoadAsync(Ct));
    }

    [Fact]
    public async Task ListDeleteAndClear_ManageEntries()
    {
        var connection = ConnectionId.New();
        var mine = Entry(_time.GetUtcNow(), connection);
        var other = Entry(_time.GetUtcNow().AddMinutes(-1));
        _history.Items.AddRange([mine, other]);
        var useCases = HistoryUseCases();

        Assert.Equal(2, (await useCases.ListAsync(null, 0, 10, Ct)).Value.Count);
        Assert.Equal(mine.Id, Assert.Single((await useCases.ListAsync(connection.Value, 0, 10, Ct)).Value).Id);
        Assert.Equal("Succeeded", (await useCases.ListAsync(null, 0, 1, Ct)).Value[0].Outcome);

        Assert.True((await useCases.DeleteEntryAsync(other.Id, Ct)).IsSuccess);
        Assert.Equal(ErrorCategory.NotFound, (await useCases.DeleteEntryAsync(other.Id, Ct)).Error!.Category);
        Assert.Equal(1, (await useCases.ClearAsync(connection.Value, Ct)).Value);
        Assert.Empty(_history.Items);
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(0, 0)]
    [InlineData(0, 501)]
    public async Task List_RejectsInvalidPaging(int skip, int take) =>
        Assert.Equal("metadata.page_size_out_of_range", (await HistoryUseCases().ListAsync(null, skip, take, Ct)).Error!.Code);

    private async Task<QueryHistoryEntry> RecordAsync(string sql)
    {
        var before = _history.Items.Count;
        await Recorder().RecordAsync(ConnectionId.New(), "fake", sql, QueryOutcome.Succeeded, 1, null, null);
        return _history.Items[before];
    }

    private QueryHistoryEntry Entry(DateTimeOffset at, ConnectionId? connection = null) =>
        new(Guid.NewGuid(), connection, "fake", "select 1", "H", false, 1, QueryOutcome.Succeeded, 1, null, null, at);
}

public sealed class CredentialStatementDetectorTests
{
    [Theory]
    [InlineData("CREATE USER ana IDENTIFIED BY 'x'")]
    [InlineData("create login ana with password = 'x'")]
    [InlineData("ALTER ROLE admin WITH LOGIN PASSWORD 'x'")]
    [InlineData("alter user ana identified by 'x'")]
    [InlineData("SET PASSWORD FOR ana = 'x'")]
    [InlineData("CREATE OR REPLACE PERSISTENT SECRET s3 (TYPE S3, KEY_ID 'a', SECRET 'b')")]
    [InlineData("CREATE CREDENTIAL c WITH IDENTITY = 'a', SECRET = 'b'")]
    [InlineData("ATTACH 'host=db user=ana pAsSwOrD=x' AS pg (TYPE POSTGRES)")]
    [InlineData("select 1 -- password is hunter2")]
    [InlineData("select 'unterminated")]
    [InlineData("select 1; /* open comment")]
    [InlineData("select 1;\nCREATE ROLE reader")]
    public void MayContainCredentials_IsTrueWhenInDoubt(string sql) =>
        Assert.True(CredentialStatementDetector.MayContainCredentials(sql));

    [Theory]
    [InlineData("select * from orders where id = 1")]
    [InlineData("insert into t (a) values ('x')")]
    [InlineData("create table users_old (id int)")]
    [InlineData("drop table t; select 2")]
    [InlineData("grant select on t to reader")]
    public void MayContainCredentials_IsFalseForOrdinaryCommands(string sql) =>
        Assert.False(CredentialStatementDetector.MayContainCredentials(sql));
}
