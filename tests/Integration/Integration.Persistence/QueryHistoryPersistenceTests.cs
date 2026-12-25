using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Editor;
using MyDataAdministrator.Domain.Queries;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;

namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>SQL history and preferences in the local database (ADR-MDA-006, DADS §14.3).</summary>
public sealed class QueryHistoryPersistenceTests : IDisposable
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));

    private string DatabasePath => Path.Combine(_directory, "mda.db");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private async Task<ServiceProvider> CreateAsync(ILoggerFactory? loggers = null)
    {
        var services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(loggers ?? NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton<TimeProvider>(_time)
            .AddMdaPersistence(new LocalStorageOptions(DatabasePath))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = services.CreateAsyncScope();
        var initialized = await scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct);
        Assert.True(initialized.IsSuccess);
        return services;
    }

    private QueryHistoryEntry Entry(ConnectionId? connection = null, DateTimeOffset? at = null, string? text = "select 1") =>
        new(Guid.NewGuid(), connection, "sqlite", text, "ABC123", false, 1, QueryOutcome.Succeeded, 12, 3, null,
            at ?? _time.GetUtcNow());

    private ConnectionProfile NewProfile() =>
        ConnectionProfile.Create(
            "Sales", new ConnectorId("sqlite"), EnvironmentKind.Test, AuthenticationKind.None,
            "db.local", null, null, null, readOnly: false, requireTls: true, 15, _time.GetUtcNow()).Value;

    [Fact]
    public async Task Repository_RoundTripsEntriesNewestFirst()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IQueryHistoryRepository>();
        var older = Entry(at: _time.GetUtcNow().AddMinutes(-5), text: null);
        var newer = Entry();

        Assert.True((await repo.AddAsync(older, Ct)).IsSuccess);
        Assert.True((await repo.AddAsync(newer, Ct)).IsSuccess);

        var listed = (await repo.ListAsync(null, 0, 10, Ct)).Value;
        Assert.Equal([newer.Id, older.Id], listed.Select(e => e.Id));
        Assert.Equal(newer, listed[0]);
        Assert.Null(listed[1].SqlText);
        Assert.Single((await repo.ListAsync(null, 1, 10, Ct)).Value);
    }

    [Fact]
    public async Task Repository_FiltersDeletesAndClears()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var repo = scope.ServiceProvider.GetRequiredService<IQueryHistoryRepository>();
        var profile = NewProfile();
        await profiles.AddAsync(profile, Ct);
        var mine = Entry(profile.Id);
        var other = Entry();
        await repo.AddAsync(mine, Ct);
        await repo.AddAsync(other, Ct);

        Assert.Equal(mine.Id, Assert.Single((await repo.ListAsync(profile.Id, 0, 10, Ct)).Value).Id);
        Assert.True((await repo.DeleteAsync(other.Id, Ct)).IsSuccess);
        Assert.Equal(ErrorCategory.NotFound, (await repo.DeleteAsync(other.Id, Ct)).Error!.Category);
        Assert.Equal(1, (await repo.ClearAsync(profile.Id, Ct)).Value);
        Assert.Empty((await repo.ListAsync(null, 0, 10, Ct)).Value);
    }

    [Fact]
    public async Task DeletingTheConnection_KeepsEntriesWithNullConnection()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var repo = scope.ServiceProvider.GetRequiredService<IQueryHistoryRepository>();
        var profile = NewProfile();
        await profiles.AddAsync(profile, Ct);
        await repo.AddAsync(Entry(profile.Id), Ct);

        Assert.True((await profiles.DeleteAsync(profile.Id, Ct)).IsSuccess);

        var kept = Assert.Single((await repo.ListAsync(null, 0, 10, Ct)).Value);
        Assert.Null(kept.ConnectionId);
        Assert.Equal("sqlite", kept.ConnectorId);
    }

    [Fact]
    public async Task Purge_RemovesByAgeThenKeepsTheNewest()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IQueryHistoryRepository>();
        var now = _time.GetUtcNow();
        var expired = Entry(at: now.AddDays(-91));
        var recent = Enumerable.Range(0, 5).Select(i => Entry(at: now.AddHours(-i))).ToArray();
        foreach (var entry in recent.Append(expired))
        {
            await repo.AddAsync(entry, Ct);
        }

        Assert.Equal(1, (await repo.PurgeAsync(now.AddDays(-90), 100, Ct)).Value);
        Assert.Equal(2, (await repo.PurgeAsync(now.AddDays(-90), 3, Ct)).Value);

        Assert.Equal(recent.Take(3).Select(e => e.Id), (await repo.ListAsync(null, 0, 10, Ct)).Value.Select(e => e.Id));
    }

    [Fact]
    public async Task Preferences_UpsertAndReadBack()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPreferenceRepository>();

        Assert.Null((await repo.GetAsync("history.mode", Ct)).Value);
        Assert.True((await repo.SetAsync("history.mode", "Full", Ct)).IsSuccess);
        Assert.True((await repo.SetAsync("history.mode", "Off", Ct)).IsSuccess);

        Assert.Equal("Off", (await repo.GetAsync("history.mode", Ct)).Value);
    }

    [Fact]
    public async Task Migration_FromThePreviousSchema_KeepsProfilesAndAddsTheNewTables()
    {
        var services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton<TimeProvider>(_time)
            .AddMdaPersistence(new LocalStorageOptions(DatabasePath))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using (services)
        {
            await using (var old = services.CreateAsyncScope())
            {
                var db = old.ServiceProvider.GetRequiredService<MdaDbContext>();
                Directory.CreateDirectory(_directory);
                await db.GetService<IMigrator>().MigrateAsync("20261219190809_AddConnectionGroups", Ct);
                Assert.Contains("20261220120553_AddQueryHistoryAndPreferences", await db.Database.GetPendingMigrationsAsync(Ct));
                // The current model has columns the old schema lacks, so the profile goes in as raw SQL.
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO connection_profiles (id, name, connector_id, environment, authentication_kind, endpoint, is_read_only, require_tls, connect_timeout_seconds, created_at_utc, updated_at_utc) "
                    + "VALUES ('11111111-1111-1111-1111-111111111111', 'Sales', 'sqlite', 'Test', 'None', 'db.local', 0, 1, 15, '2026-12-20T00:00:00.0000000Z', '2026-12-20T00:00:00.0000000Z')",
                    Ct);
            }

            await using var upgrade = services.CreateAsyncScope();
            var initialized = await upgrade.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct);

            Assert.True(initialized.IsSuccess);
            Assert.Single(Directory.GetFiles(_directory, "*.bak"));
            Assert.Single((await upgrade.ServiceProvider.GetRequiredService<IConnectionProfileRepository>().ListAsync(Ct)).Value);
            Assert.True((await upgrade.ServiceProvider.GetRequiredService<IQueryHistoryRepository>().AddAsync(Entry(), Ct)).IsSuccess);
        }

        SqliteConnection.ClearAllPools();
        using var raw = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        raw.Open();
        using var command = raw.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name IN ('ix_query_history_executed_at_utc','ix_query_history_connection_id')";
        Assert.Equal(2L, (long)command.ExecuteScalar()!);
    }

    [Fact]
    public async Task HundredThousandEntries_ArePurgedAndListed_InOnePassPerCommand()
    {
        var log = new CommandLog();
        using var services = await CreateAsync(log);
        const int total = 100_000;
        BulkInsert(total);

        await using var scope = services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IQueryHistoryRepository>();
        log.Commands.Clear();

        Assert.True((await repo.AddAsync(Entry(), Ct)).IsSuccess);
        var removed = (await repo.PurgeAsync(_time.GetUtcNow().AddDays(-90), 10_000, Ct)).Value;
        var first = (await repo.ListAsync(null, 0, 50, Ct)).Value;
        Assert.True((await repo.ListAsync(new ConnectionId(Guid.NewGuid()), 0, 50, Ct)).IsSuccess);

        Assert.Equal(total + 1 - 10_000, removed);
        Assert.Equal(50, first.Count);

        // The plan says whether the work grows with the table; a clock would only say how busy the machine is.
        var reads = log.Commands.Where(sql => sql.Contains("query_history", StringComparison.Ordinal) && !sql.StartsWith("INSERT", StringComparison.Ordinal)).ToArray();
        Assert.Equal(5, reads.Length);
        Assert.Equal(2, reads.Count(sql => sql.StartsWith("DELETE", StringComparison.Ordinal)));
        Assert.All(reads, sql =>
        {
            var plan = Plan(sql);
            if (sql.StartsWith("DELETE", StringComparison.Ordinal))
            {
                Assert.Contains("ix_query_history_executed_at_utc", plan, StringComparison.Ordinal);
            }

            Assert.DoesNotContain("TEMP B-TREE", plan, StringComparison.Ordinal);
            Assert.DoesNotContain("CORRELATED", plan, StringComparison.Ordinal);
            Assert.DoesNotContain("LIST SUBQUERY", plan, StringComparison.Ordinal);
        });
    }

    private string Plan(string sql)
    {
        using var raw = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        raw.Open();
        using var command = raw.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + sql;
        foreach (var name in System.Text.RegularExpressions.Regex.Matches(sql, @"@\w+").Select(m => m.Value).Distinct())
        {
            command.Parameters.AddWithValue(name, 1);
        }

        using var reader = command.ExecuteReader();
        var lines = new List<string>();
        while (reader.Read())
        {
            lines.Add(reader.GetString(3));
        }

        return string.Join('\n', lines);
    }

    /// <summary>Keeps the text of the commands that EF Core sends.</summary>
    private sealed class CommandLog : ILoggerFactory, ILogger
    {
        public List<string> Commands { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Id == Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.CommandExecuted.Id
                && state is IEnumerable<KeyValuePair<string, object?>> values
                && values.FirstOrDefault(v => v.Key == "commandText").Value is string text)
            {
                Commands.Add(text);
            }
        }

        public void Dispose()
        {
        }
    }

    private void BulkInsert(int count)
    {
        using var raw = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        raw.Open();
        using var transaction = raw.BeginTransaction();
        using var command = raw.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "INSERT INTO query_history (id, connector_id, sql_text, sql_hash, text_truncated, statement_count, outcome, duration_ms, executed_at_utc) " +
            "VALUES ($id, 'sqlite', 'select 1', 'H', 0, 1, 'Succeeded', 1, $at)";
        var id = command.Parameters.Add("$id", SqliteType.Text);
        var at = command.Parameters.Add("$at", SqliteType.Text);
        var start = _time.GetUtcNow().AddMinutes(-count);
        for (var i = 0; i < count; i++)
        {
            id.Value = Guid.NewGuid().ToString("D");
            at.Value = start.AddMinutes(i).UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private EditorDraft Draft(ConnectionId connection, int order, string? text = "select 1", string? path = null) =>
        new(Guid.NewGuid(), connection, "sqlite", $"tab {order}", path, text, 2, order, _time.GetUtcNow());

    [Fact]
    public async Task EditorDrafts_ReplaceAddsUpdatesAndRemoves_AndListsInOrder()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var profile = NewProfile();
        Assert.True((await profiles.AddAsync(profile, Ct)).IsSuccess);
        var repo = scope.ServiceProvider.GetRequiredService<IEditorDraftRepository>();
        var a = Draft(profile.Id, 0);
        var b = Draft(profile.Id, 1, text: null, path: "/tmp/b.sql");
        var c = Draft(profile.Id, 2);

        Assert.True((await repo.ReplaceAsync(profile.Id, null, [a, b, c], Ct)).IsSuccess);
        Assert.True((await repo.ReplaceAsync(profile.Id, null, [c with { Order = 0, SqlText = "select 3" }, a with { Order = 1 }], Ct)).IsSuccess);

        var listed = (await repo.ListAsync(profile.Id, null, Ct)).Value;
        Assert.Equal([c.Id, a.Id], listed.Select(d => d.Id));
        Assert.Equal("select 3", listed[0].SqlText);
        Assert.Equal(2, listed[0].CaretOffset);
        Assert.Equal(_time.GetUtcNow(), listed[0].UpdatedAtUtc);
    }

    [Fact]
    public async Task EditorDrafts_AreRemovedWithTheirConnection_AndKeptApartPerConnection()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var one = NewProfile();
        var two = NewProfile();
        Assert.True((await profiles.AddAsync(one, Ct)).IsSuccess);
        Assert.True((await profiles.AddAsync(two, Ct)).IsSuccess);
        var repo = scope.ServiceProvider.GetRequiredService<IEditorDraftRepository>();
        await repo.ReplaceAsync(one.Id, null, [Draft(one.Id, 0)], Ct);
        await repo.ReplaceAsync(two.Id, null, [Draft(two.Id, 0)], Ct);

        Assert.True((await profiles.DeleteAsync(one.Id, Ct)).IsSuccess);

        Assert.Empty((await repo.ListAsync(one.Id, null, Ct)).Value);
        Assert.Single((await repo.ListAsync(two.Id, null, Ct)).Value);
    }

    [Fact]
    public async Task EditorDrafts_OfAnotherDatabaseAreKeptApart()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var profile = NewProfile();
        Assert.True((await profiles.AddAsync(profile, Ct)).IsSuccess);
        var repo = scope.ServiceProvider.GetRequiredService<IEditorDraftRepository>();
        var own = Draft(profile.Id, 0, "select 'own'");
        var other = Draft(profile.Id, 0, "select 'other'");

        Assert.True((await repo.ReplaceAsync(profile.Id, null, [own], Ct)).IsSuccess);
        Assert.True((await repo.ReplaceAsync(profile.Id, "sales", [other], Ct)).IsSuccess);

        Assert.Equal([own.Id], (await repo.ListAsync(profile.Id, null, Ct)).Value.Select(d => d.Id));
        Assert.Equal([other.Id], (await repo.ListAsync(profile.Id, "sales", Ct)).Value.Select(d => d.Id));
        Assert.True((await repo.ReplaceAsync(profile.Id, "sales", [], Ct)).IsSuccess);
        Assert.Single((await repo.ListAsync(profile.Id, null, Ct)).Value);
    }

    private AuditEvent Audit(ConnectionId? connection, DateTimeOffset at, string? details = "{\"intent\":\"Write\"}") =>
        new(Guid.NewGuid(), connection, "query.execute", "ORDERS", AuditOutcome.Succeeded, at, Guid.NewGuid(), details);

    [Fact]
    public async Task Audit_RoundTripsNewestFirst_AndKeepsOnlyFacts()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAuditRepository>();
        var older = Audit(null, _time.GetUtcNow().AddMinutes(-5));
        var newer = Audit(null, _time.GetUtcNow());

        Assert.True((await repo.AddAsync(older, Ct)).IsSuccess);
        Assert.True((await repo.AddAsync(newer, Ct)).IsSuccess);

        var listed = (await repo.ListAsync(null, null, null, 0, 10, Ct)).Value;
        Assert.Equal([newer.Id, older.Id], listed.Select(e => e.Id));
        Assert.Equal("ORDERS", listed[0].Target);
        Assert.Equal(AuditOutcome.Succeeded, listed[0].Outcome);
        Assert.Equal(newer.CorrelationId, listed[0].CorrelationId);
        Assert.Equal(_time.GetUtcNow(), listed[0].OccurredAtUtc);
    }

    [Fact]
    public async Task Audit_FiltersAndClears()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var profile = NewProfile();
        Assert.True((await profiles.AddAsync(profile, Ct)).IsSuccess);
        var repo = scope.ServiceProvider.GetRequiredService<IAuditRepository>();
        await repo.AddAsync(Audit(profile.Id, _time.GetUtcNow()), Ct);
        await repo.AddAsync(Audit(null, _time.GetUtcNow().AddMinutes(-1)) with { Operation = "admin.table.drop", Outcome = AuditOutcome.Blocked }, Ct);

        Assert.Single((await repo.ListAsync(profile.Id, null, null, 0, 10, Ct)).Value);
        Assert.Single((await repo.ListAsync(null, AuditOutcome.Blocked, null, 0, 10, Ct)).Value);
        Assert.Single((await repo.ListAsync(null, null, "admin.", 0, 10, Ct)).Value);
        Assert.Equal(1, (await repo.ClearAsync(profile.Id, Ct)).Value);
        Assert.Equal(1, (await repo.ClearAsync(null, Ct)).Value);
    }

    [Fact]
    public async Task Audit_DeletingTheConnection_KeepsEventsWithNullConnection()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var profile = NewProfile();
        Assert.True((await profiles.AddAsync(profile, Ct)).IsSuccess);
        var repo = scope.ServiceProvider.GetRequiredService<IAuditRepository>();
        await repo.AddAsync(Audit(profile.Id, _time.GetUtcNow()), Ct);

        Assert.True((await profiles.DeleteAsync(profile.Id, Ct)).IsSuccess);

        var kept = Assert.Single((await repo.ListAsync(null, null, null, 0, 10, Ct)).Value);
        Assert.Null(kept.ConnectionId);
    }

    [Fact]
    public async Task Audit_PurgeRemovesByAgeThenByCount()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAuditRepository>();
        await repo.AddAsync(Audit(null, _time.GetUtcNow().AddDays(-200)), Ct);
        for (var i = 0; i < 5; i++)
        {
            await repo.AddAsync(Audit(null, _time.GetUtcNow().AddMinutes(-i)), Ct);
        }

        var purged = await repo.PurgeAsync(_time.GetUtcNow().AddDays(-7), 3, Ct);

        Assert.Equal(1 + 2, purged.Value);
        Assert.Equal(3, (await repo.ListAsync(null, null, null, 0, 10, Ct)).Value.Count);
    }
}
