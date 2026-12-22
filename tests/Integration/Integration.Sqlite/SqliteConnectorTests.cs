using Microsoft.Data.Sqlite;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Sqlite;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.IntegrationTests.Sqlite;

public sealed class SqliteConnectorTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-sqlite", Guid.NewGuid().ToString("N"));
    private readonly SqliteConnector _connector = new(TimeProvider.System);
    private readonly List<IDatabaseSession> _sessions = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string DatabasePath => Path.Combine(_directory, "app.db");

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        await using var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """"
            CREATE TABLE "odd/name ""q""" (id INTEGER PRIMARY KEY, label TEXT UNIQUE, total REAL GENERATED ALWAYS AS (id * 1.5));
            CREATE INDEX ix_label ON "odd/name ""q""" (label DESC);
            CREATE VIEW v_items AS SELECT id, label FROM "odd/name ""q""";
            CREATE TRIGGER tr_items AFTER INSERT ON "odd/name ""q""" BEGIN SELECT 1; END;
            CREATE TABLE numbers (n INTEGER);
            WITH RECURSIVE c(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM c WHERE x < 10050) INSERT INTO numbers SELECT x FROM c;
            INSERT INTO "odd/name ""q""" (label) VALUES ('a'), ('b');
            """";
        await command.ExecuteNonQueryAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

    private ConnectionOptions Options(string? endpoint = null, bool readOnly = false) =>
        new(endpoint ?? DatabasePath, null, null, null, readOnly, false, TimeSpan.FromSeconds(5), new Dictionary<string, string>());

    private async Task<IDatabaseSession> OpenAsync(bool readOnly = false)
    {
        var session = (await _connector.ConnectionFactory.OpenAsync(Options(readOnly: readOnly), Ct)).Value;
        _sessions.Add(session);
        return session;
    }

    private Task<Result<QueryExecutionResult>> RunAsync(IDatabaseSession session, string sql) =>
        _connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(sql, new Dictionary<string, object?>(), null, false), null, Ct);

    [Theory]
    [InlineData("", "sqlite.endpoint_required")]
    [InlineData("file:app.db?mode=rwc", "sqlite.uri_not_supported")]
    [InlineData("FILE:x.db", "sqlite.uri_not_supported")]
    public async Task InvalidEndpoints_AreRejectedBeforeOpening(string endpoint, string code)
    {
        var result = await _connector.ConnectionFactory.TestAsync(Options(endpoint), Ct);

        Assert.Equal(code, result.Error!.Code);
    }

    [Fact]
    public async Task Backup_CopiesTheDatabaseToANewFile_AndRestoreIsUnsupported()
    {
        var backup = _connector.Backup!;
        var copy = Path.Combine(_directory, "copy.db");
        var session = await OpenAsync();

        var script = backup.BuildBackup(null, copy).Value;
        var run = await _connector.QueryExecutor.ExecuteAsync(session, script.Main, null, Ct);

        Assert.True(run.IsSuccess, run.Error?.ToString());
        Assert.True(File.Exists(copy));
        await using var check = new SqliteConnection($"Data Source={copy};Pooling=False;Mode=ReadOnly");
        await check.OpenAsync(Ct);
        await using var command = check.CreateCommand();
        command.CommandText = "SELECT count(*) FROM numbers";
        Assert.NotNull(await command.ExecuteScalarAsync(Ct));
        Assert.Equal("backup.restore_unsupported", backup.BuildRestore(null, copy).Error!.Code);
    }

    [Fact]
    public async Task MissingFile_IsNotFoundAndIsNotCreated()
    {
        var missing = Path.Combine(_directory, "typo.db");

        var result = await _connector.ConnectionFactory.TestAsync(Options(missing), Ct);

        Assert.Equal("sqlite.file_not_found", result.Error!.Code);
        Assert.False(File.Exists(missing));
    }

    [Fact]
    public async Task FileThatIsNotADatabase_FailsOnTest()
    {
        var text = Path.Combine(_directory, "notes.txt");
        await File.WriteAllTextAsync(text, new string('x', 4096), Ct);

        var result = await _connector.ConnectionFactory.TestAsync(Options(text), Ct);

        Assert.Equal("sqlite.not_a_database", result.Error!.Code);
    }

    [Fact]
    public async Task Test_ReportsFileNameAndEngineVersion()
    {
        var info = (await _connector.ConnectionFactory.TestAsync(Options(), Ct)).Value;

        Assert.Equal("app.db", info.ServerIdentity);
        Assert.Matches(@"^3\.\d+\.\d+", info.ServerVersion);
    }

    [Fact]
    public async Task ReadOnlyProfile_IsEnforcedByTheEngine()
    {
        var session = await OpenAsync(readOnly: true);

        var result = await RunAsync(session, "DELETE FROM numbers");

        Assert.Equal("sqlite.read_only", result.Error!.Code);
        Assert.Equal(ErrorCategory.Authorization, result.Error.Category);
    }

    [Fact]
    public async Task ClosingSession_ReleasesTheFile()
    {
        var session = await OpenAsync();
        await session.DisposeAsync();

        File.Move(DatabasePath, DatabasePath + ".moved");
        File.Move(DatabasePath + ".moved", DatabasePath);
    }

    [Fact]
    public async Task Execute_MultipleResultSetsAndRowsAffected()
    {
        var session = await OpenAsync();

        var result = (await RunAsync(session, "SELECT 1 AS a; UPDATE numbers SET n = n WHERE n <= 5; SELECT 'x' AS b, NULL AS c")).Value;

        Assert.Equal(2, result.ResultSets.Count);
        Assert.Equal(["b", "c"], result.ResultSets[1].Columns.Select(c => c.Name));
        Assert.Equal(5, result.RowsAffected);
        var row = await result.ResultSets[1].Rows.FirstAsync(Ct);
        Assert.Equal("x", row[0]);
        Assert.Null(row[1]);
    }

    [Fact]
    public async Task Execute_BuffersAtMostTheLimitPerResultSet()
    {
        var session = await OpenAsync();

        var result = (await RunAsync(session, "SELECT n FROM numbers")).Value;

        Assert.Equal(SqliteQueryExecutor.MaxBufferedRowsPerSet, await result.ResultSets.Single().Rows.CountAsync(Ct));
    }

    [Fact]
    public async Task Execute_ConstraintViolation_IsConstraintError()
    {
        var session = await OpenAsync();

        var result = await RunAsync(session, "INSERT INTO \"odd/name \"\"q\"\"\" (label) VALUES ('a')");

        Assert.Equal(ErrorCategory.Constraint, result.Error!.Category);
    }

    [Fact]
    public async Task Transactions_RejectUnsupportedIsolationAndNesting()
    {
        var session = await OpenAsync();

        Assert.True((await session.BeginTransactionAsync(new TransactionOptions("REPEATABLE READ", false), Ct)).IsUnsupported);
        Assert.True((await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct)).IsSuccess);
        Assert.Equal("sqlite.transaction_open", (await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct)).Error!.Code);
        Assert.True((await session.RollbackAsync(Ct)).IsSuccess);
    }

    [Fact]
    public async Task Metadata_WalksSchemaTableAndChildren()
    {
        var session = await OpenAsync(readOnly: true);
        var provider = _connector.MetadataProvider;

        var main = Assert.Single((await provider.GetChildrenAsync(session, new MetadataQuery(null, null, null, 100, null), Ct)).Value);
        Assert.Equal(DatabaseObjectKind.Schema, main.Kind);
        Assert.Equal("main", main.Name);

        var objects = (await provider.GetChildrenAsync(session, new MetadataQuery(main.Id, null, null, 100, null), Ct)).Value;
        Assert.Equal(["numbers", "odd/name \"q\"", "v_items"], objects.Select(o => o.Name));
        Assert.Equal(DatabaseObjectKind.View, objects[2].Kind);

        var children = (await provider.GetChildrenAsync(session, new MetadataQuery(objects[1].Id, null, null, 100, null), Ct)).Value;
        Assert.Equal(["id", "label", "total"], children.Where(c => c.Kind == DatabaseObjectKind.Column).Select(c => c.Name));
        Assert.Equal("true", children.Single(c => c.Name == "total").Properties["generated"]);
        Assert.Contains(children, c => c is { Kind: DatabaseObjectKind.Index, Name: "ix_label" });
        Assert.Contains(children, c => c.Kind == DatabaseObjectKind.Index && c.Properties["origin"] == "u");
        Assert.Contains(children, c => c is { Kind: DatabaseObjectKind.Trigger, Name: "tr_items" });
    }

    [Fact]
    public async Task Metadata_FiltersSearchesAndPages()
    {
        var session = await OpenAsync(readOnly: true);
        var provider = _connector.MetadataProvider;
        const string schema = "schema/main";

        var views = (await provider.GetChildrenAsync(session, new MetadataQuery(schema, DatabaseObjectKind.View, null, 100, null), Ct)).Value;
        Assert.Equal(["v_items"], views.Select(v => v.Name));

        var search = (await provider.GetChildrenAsync(session, new MetadataQuery(schema, null, "NUM", 100, null), Ct)).Value;
        Assert.Equal(["numbers"], search.Select(v => v.Name));

        var second = (await provider.GetChildrenAsync(session, new MetadataQuery(schema, null, null, 1, "1"), Ct)).Value;
        Assert.Equal(["odd/name \"q\""], second.Select(v => v.Name));

        Assert.Equal("sqlite.invalid_continuation", (await provider.GetChildrenAsync(session, new MetadataQuery(schema, null, null, 1, "-1"), Ct)).Error!.Code);
        Assert.Equal("sqlite.invalid_object_id", (await provider.GetChildrenAsync(session, new MetadataQuery("table/main", null, null, 1, null), Ct)).Error!.Code);
    }

    [Fact]
    public async Task CreateScripts_ForTableViewIndexAndTrigger()
    {
        var session = await OpenAsync(readOnly: true);
        var provider = _connector.MetadataProvider;
        var table = new SqliteObjectId(DatabaseObjectKind.Table, "main", null, "odd/name \"q\"").Value;

        Assert.StartsWith("CREATE TABLE \"odd/name \"\"q\"\"\"", (await provider.GetCreateScriptAsync(session, table, Ct)).Value, StringComparison.Ordinal);
        Assert.StartsWith("CREATE VIEW", (await provider.GetCreateScriptAsync(session, "view/main/v_items", Ct)).Value, StringComparison.Ordinal);
        Assert.StartsWith("CREATE INDEX", (await provider.GetCreateScriptAsync(session, "index/main/ix_label", Ct)).Value, StringComparison.Ordinal);
        Assert.StartsWith("CREATE TRIGGER", (await provider.GetCreateScriptAsync(session, "trigger/main/tr_items", Ct)).Value, StringComparison.Ordinal);
        Assert.Equal("sqlite.object_not_found", (await provider.GetCreateScriptAsync(session, "table/main/nope", Ct)).Error!.Code);
        Assert.True((await provider.GetCreateScriptAsync(session, "column/main/numbers/n", Ct)).IsUnsupported);
    }

    [Fact]
    public void TypeMapper_ConvertsStorageClasses()
    {
        var mapper = _connector.TypeMapper;

        Assert.Equal("INTEGER", mapper.GetDisplayType(typeof(long), null));
        Assert.Equal("VARCHAR(10)", mapper.GetDisplayType(typeof(string), "VARCHAR(10)"));
        Assert.True(mapper.TryConvertFromProvider(42L, typeof(int), out var asInt));
        Assert.Equal(42, asInt);
        Assert.True(mapper.TryConvertFromProvider(null, typeof(int?), out var none));
        Assert.Null(none);
        Assert.False(mapper.TryConvertFromProvider(null, typeof(int), out _));
        Assert.False(mapper.TryConvertFromProvider("abc", typeof(int), out _));
        Assert.True(mapper.TryConvertFromProvider("2026-12-19T10:00:00Z", typeof(DateTimeOffset), out var date));
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero), date);
    }
}
