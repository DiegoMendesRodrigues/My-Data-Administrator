using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Engines.Sql;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.ContractTests.Connectors;

/// <summary>
/// Behavior every official connector must have (DADS §9, §19). A connector's test class inherits
/// this suite and provides a disposable database seeded with the <c>contract_items</c> table:
/// <c>id</c> integer primary key and <c>name</c> text, holding (1, 'alpha'), (2, 'beta'), (3, 'gamma').
/// </summary>
public abstract class ConnectorContractTests : IAsyncLifetime
{
    /// <summary>Secret value that must never appear in errors or descriptions.</summary>
    protected const string CanarySecret = "contract-canary-secret-7f3a";

    private static readonly string[] CoreCapabilities =
    [
        CapabilityKeys.QueryExecute, CapabilityKeys.QueryCancel, CapabilityKeys.Transactions, CapabilityKeys.MetadataBrowse,
    ];

    private readonly List<IDatabaseSession> _sessions = [];

    /// <summary>Cancellation token of the running test.</summary>
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The connector under test.</summary>
    protected IDatabaseConnector Connector { get; private set; } = null!;

    /// <summary>Text after a <c>SELECT literal</c> that a dialect needs (<c> FROM DUAL</c> in Oracle).</summary>
    protected virtual string LiteralSelectSuffix => string.Empty;

    /// <summary>A column name that needs quoting; databases that cannot quote a double quote override it.</summary>
    protected virtual string OddColumn => "na\"me";

    /// <summary>Selects every row of <c>contract_items</c> ordered by <c>id</c>.</summary>
    protected virtual string SelectItemsSql => "SELECT id, name FROM contract_items ORDER BY id";

    /// <summary>Counts rows of <c>contract_items</c>.</summary>
    protected virtual string CountItemsSql => "SELECT COUNT(*) FROM contract_items";

    /// <summary>Inserts a row whose name comes from the <c>name</c> parameter.</summary>
    protected virtual string InsertItemSql => "INSERT INTO contract_items (name) VALUES (@name)";

    /// <summary>Selects the row whose id is the <c>id</c> parameter.</summary>
    protected virtual string SelectItemByIdSql => "SELECT name FROM contract_items WHERE id = @id";

    /// <summary>A statement with a syntax error.</summary>
    protected virtual string InvalidSql => "SELEC id FROM contract_items";

    /// <summary>A statement that runs until cancelled.</summary>
    protected abstract string LongRunningSql { get; }

    /// <inheritdoc />
    public async ValueTask InitializeAsync() => Connector = await CreateConnectorAsync();

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync();
        }

        await DisposeDatabaseAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>Creates the connector and the seeded disposable database.</summary>
    protected abstract Task<IDatabaseConnector> CreateConnectorAsync();

    /// <summary>Options that reach the seeded database.</summary>
    protected abstract ConnectionOptions ValidOptions(bool readOnly, SecretLease? secret = null);

    /// <summary>Options that cannot connect (missing database, unreachable host...).</summary>
    protected abstract ConnectionOptions UnreachableOptions(SecretLease? secret = null);

    /// <summary>Drops the disposable database.</summary>
    protected abstract Task DisposeDatabaseAsync();

    [Fact]
    public void Descriptor_IsComplete()
    {
        var descriptor = Connector.Descriptor;

        Assert.False(string.IsNullOrWhiteSpace(descriptor.Id));
        Assert.Equal(descriptor.Id.ToLowerInvariant(), descriptor.Id);
        Assert.False(string.IsNullOrWhiteSpace(descriptor.DisplayName));
        Assert.False(string.IsNullOrWhiteSpace(descriptor.Family));
        Assert.False(string.IsNullOrWhiteSpace(descriptor.Version));
        Assert.Contains("windows", descriptor.SupportedPlatforms);
        Assert.Contains("linux", descriptor.SupportedPlatforms);
        Assert.NotEmpty(descriptor.SupportedAuthenticationKinds);
        Assert.All(descriptor.SupportedAuthenticationKinds, k => Assert.True(Enum.TryParse<AuthenticationKind>(k, out _), k));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Manifest_DeclaresEveryCoreCapability(bool readOnly)
    {
        var context = new ConnectionContext(ConnectionId.New(), new ConnectorId(Connector.Descriptor.Id), EnvironmentKind.Local, readOnly, null);

        var manifest = Connector.CapabilityProvider.GetManifest(context);

        Assert.Equal(Connector.Descriptor.Id, manifest.ConnectorId, ignoreCase: true);
        Assert.All(CoreCapabilities, key => Assert.NotNull(manifest.Find(key)));
        Assert.All(manifest.Capabilities, c => Assert.True(Enum.IsDefined(c.State)));
        Assert.Equal(manifest.Capabilities.Count, manifest.Capabilities.Select(c => c.Key).Distinct().Count());
        Assert.Equal(CapabilityState.Unsupported, manifest.GetState("contract.not_a_capability"));
    }

    [Fact]
    public async Task Test_ValidOptions_Succeeds()
    {
        var info = (await Connector.ConnectionFactory.TestAsync(ValidOptions(readOnly: false), Ct)).Value;

        Assert.False(string.IsNullOrWhiteSpace(info.ServerIdentity));
        Assert.True(info.Latency >= TimeSpan.Zero);
    }

    [Fact]
    public async Task Test_Unreachable_FailsWithoutThrowingOrLeakingSecret()
    {
        using var lease = new SecretLease(CanarySecret.ToCharArray());

        var result = await Connector.ConnectionFactory.TestAsync(UnreachableOptions(lease), Ct);

        Assert.True(result.IsFailure);
        Assert.False(result.IsCancelled);
        AssertNoCanary(result.Error);
    }

    [Fact]
    public async Task Open_ReturnsOpenSessionThatClosesOnDispose()
    {
        var connectionId = ConnectionId.New();
        var session = (await Connector.ConnectionFactory.OpenAsync(ValidOptions(false) with { ConnectionId = connectionId }, Ct)).Value;

        Assert.True(session.IsOpen);
        Assert.Equal(SessionState.Open, session.Descriptor.State);
        Assert.Equal(connectionId, session.Descriptor.ConnectionId);
        Assert.Equal(Connector.Descriptor.Id, session.Descriptor.ConnectorId.Value, ignoreCase: true);

        await session.DisposeAsync();
        await session.DisposeAsync();
        Assert.False(session.IsOpen);
    }

    [Fact]
    public async Task Execute_Select_ReturnsColumnsAndRows()
    {
        var session = await OpenAsync(readOnly: false);

        var result = (await ExecuteAsync(session, SelectItemsSql)).Value;

        var set = Assert.Single(result.ResultSets);
        Assert.Equal(["id", "name"], set.Columns.Select(c => c.Name.ToLowerInvariant()));
        var rows = await ReadAllAsync(set);
        Assert.Equal(["alpha", "beta", "gamma"], rows.Select(r => r[1]));
        Assert.Equal(1L, Convert.ToInt64(rows[0][0], System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Execute_BindsParametersInsteadOfConcatenating()
    {
        var session = await OpenAsync(readOnly: false);

        var byId = (await ExecuteAsync(session, SelectItemByIdSql, ("id", 2))).Value;
        Assert.Equal("beta", (await ReadAllAsync(byId.ResultSets.Single())).Single()[0]);

        var hostile = "x'); DROP TABLE contract_items; --";
        Assert.True((await ExecuteAsync(session, InsertItemSql, ("name", hostile))).IsSuccess);
        Assert.Equal(4L, await CountAsync(session));
    }

    [Fact]
    public async Task Execute_InvalidSql_FailsWithSyntaxOrProviderError()
    {
        var session = await OpenAsync(readOnly: false);

        var result = await ExecuteAsync(session, InvalidSql);

        Assert.True(result.IsFailure);
        Assert.Contains(result.Error.Category, new[] { ErrorCategory.Syntax, ErrorCategory.Provider });
        Assert.True(session.IsOpen, "A failed statement must not break the session.");
        Assert.True((await ExecuteAsync(session, CountItemsSql)).IsSuccess);
    }

    // ADR-MDA-072: another database of the same server is the same options pointed elsewhere.
    [Fact]
    public async Task Open_OtherDatabaseOfTheServer_SeesThatDatabase()
    {
        if (Connector.Descriptor.DefaultDatabase is not { } other)
        {
            return;
        }

        var opened = await Connector.ConnectionFactory.OpenAsync(ValidOptions(false) with { DatabaseOrCatalog = other }, Ct);
        Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Message : null);
        await using var session = opened.Value;

        var roots = await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(null, null, null, 1000, null), Ct);
        Assert.NotEmpty(roots.Value);
        Assert.True((await ExecuteAsync(session, CountItemsSql)).IsFailure, "The seeded table belongs to the first database only.");
    }

    [Fact]
    public async Task Execute_ReadOnlySession_RejectsWrites()
    {
        var session = await OpenAsync(readOnly: true);

        var result = await ExecuteAsync(session, InsertItemSql, ("name", "blocked"));

        Assert.True(result.IsFailure);
        Assert.Equal(3L, await CountAsync(await OpenAsync(readOnly: false)));
    }

    [Fact]
    public async Task Execute_AlreadyCancelled_ReturnsCancelled()
    {
        var session = await OpenAsync(readOnly: false);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var result = await Connector.QueryExecutor.ExecuteAsync(session, Command(CountItemsSql), null, cts.Token);

        Assert.True(result.IsCancelled);
    }

    [Fact]
    public async Task Execute_CancelWhileRunning_ReturnsCancelledAndSessionStaysUsable()
    {
        var session = await OpenAsync(readOnly: false);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        var result = await Connector.QueryExecutor
            .ExecuteAsync(session, Command(LongRunningSql), null, cts.Token)
            .WaitAsync(TimeSpan.FromSeconds(20), Ct);

        Assert.True(result.IsCancelled, result.Error?.ToString());
        Assert.Equal(3L, await CountAsync(session));
    }

    [Fact]
    public async Task Execute_AfterDispose_FailsWithoutThrowing()
    {
        var session = await OpenAsync(readOnly: false);
        await session.DisposeAsync();

        var result = await ExecuteAsync(session, CountItemsSql);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task Execute_ForeignSession_FailsWithoutThrowing()
    {
        await using var foreign = new ForeignSession();

        var result = await ExecuteAsync(foreign, CountItemsSql);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task Transactions_RollbackDiscardsChanges()
    {
        var session = await OpenAsync(readOnly: false);
        Assert.SkipUnless(
            Connector.CapabilityProvider.GetManifest(Context(false)).GetState(CapabilityKeys.Transactions).IsUsable(),
            "Connector declares no transactions.");

        Assert.True((await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct)).IsSuccess);
        Assert.True((await ExecuteAsync(session, InsertItemSql, ("name", "temp"))).IsSuccess);
        Assert.Equal(4L, await CountAsync(session));
        Assert.True((await session.RollbackAsync(Ct)).IsSuccess);

        Assert.Equal(3L, await CountAsync(session));
        Assert.True((await session.CommitAsync(Ct)).IsFailure, "Commit without a transaction must fail.");
    }

    [Fact]
    public async Task Transactions_InTheDeclaredSnapshotLevel_DoNotSeeWhatOthersCommit()
    {
        Assert.SkipWhen(Connector.SnapshotIsolationLevel is null, "Connector declares no snapshot level.");
        var reader = await OpenAsync(readOnly: false);
        var writer = await OpenAsync(readOnly: false);

        Assert.True((await reader.BeginTransactionAsync(new TransactionOptions(Connector.SnapshotIsolationLevel, true), Ct)).IsSuccess);
        Assert.Equal(3L, await CountAsync(reader));
        Assert.True((await ExecuteAsync(writer, InsertItemSql, ("name", "later"))).IsSuccess);

        Assert.Equal(3L, await CountAsync(reader));
        Assert.True((await reader.RollbackAsync(Ct)).IsSuccess);
        Assert.Equal(4L, await CountAsync(reader));
    }

    [Fact]
    public async Task Transactions_CommitKeepsChanges()
    {
        var session = await OpenAsync(readOnly: false);
        Assert.SkipUnless(
            Connector.CapabilityProvider.GetManifest(Context(false)).GetState(CapabilityKeys.Transactions).IsUsable(),
            "Connector declares no transactions.");

        await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct);
        await ExecuteAsync(session, InsertItemSql, ("name", "kept"));
        Assert.True((await session.CommitAsync(Ct)).IsSuccess);

        Assert.Equal(4L, await CountAsync(await OpenAsync(readOnly: false)));
    }

    [Fact]
    public async Task Transactions_ASecondBeginOrAnEndWithoutBegin_IsAnError_AndTheFirstOneGoesOn()
    {
        var session = await OpenAsync(readOnly: false);
        Assert.SkipUnless(
            Connector.CapabilityProvider.GetManifest(Context(false)).GetState(CapabilityKeys.Transactions).IsUsable(),
            "Connector declares no transactions.");

        Assert.True((await session.RollbackAsync(Ct)).IsFailure);
        Assert.True((await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct)).IsSuccess);
        Assert.True((await ExecuteAsync(session, InsertItemSql, ("name", "temp"))).IsSuccess);
        Assert.True((await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct)).IsFailure);

        Assert.Equal(4L, await CountAsync(session));
        Assert.True((await session.RollbackAsync(Ct)).IsSuccess);
        Assert.Equal(3L, await CountAsync(session));
    }

    [Fact]
    public async Task Execute_ManyAtOnceOnOneSession_WaitForEachOther()
    {
        var session = await OpenAsync(readOnly: false);

        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => Task.Run(
            async () =>
            {
                var set = (await ExecuteAsync(session, SelectItemByIdSql, ("id", (i % 3) + 1))).Value.ResultSets.Single();
                return (await ReadAllAsync(set)).Single()[0];
            },
            Ct)));

        Assert.Equal(Enumerable.Range(0, 12).Select(i => new[] { "alpha", "beta", "gamma" }[i % 3]), results);
    }

    [Fact]
    public async Task Dispose_WhileACommandRuns_EndsItWithAResult()
    {
        var session = await OpenAsync(readOnly: false);
        var running = Task.Run(() => ExecuteAsync(session, LongRunningSql), Ct);
        await Task.Delay(300, Ct);

        await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20), Ct);
        var result = await running.WaitAsync(TimeSpan.FromSeconds(20), Ct);

        Assert.True(result.IsFailure);
        Assert.False(session.IsOpen);
    }

    [Fact]
    public async Task Metadata_FindsTheSeededTableAndItsColumns()
    {
        var session = await OpenAsync(readOnly: true);
        var provider = Connector.MetadataProvider;

        var table = await FindAsync(provider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0);
        Assert.NotNull(table);

        var columns = (await provider.GetChildrenAsync(session, new MetadataQuery(table.Id, DatabaseObjectKind.Column, null, 100, null), Ct)).Value;
        Assert.Equal(["id", "name"], columns.Select(c => c.Name.ToLowerInvariant()));
        Assert.All(columns, c => Assert.Equal(table.Id, c.ParentId));
        Assert.Contains(columns, c => c.IsPrimaryKey == true);
    }

    [Fact]
    public async Task Browse_PagesByKeyAndByOffset_WithoutLosingOrRepeatingRows()
    {
        var session = await OpenAsync(readOnly: true);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;
        var columns = (await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.Id, DatabaseObjectKind.Column, null, 100, null), Ct)).Value
            .Select(c => new BrowseColumn(c.Name, c.IsPrimaryKey == true, c.Name.Equals("id", StringComparison.OrdinalIgnoreCase) ? BrowseValueKind.Integer : BrowseValueKind.Text))
            .ToArray();
        var key = columns.First(c => c.IsPrimaryKey);

        var first = await BrowseAsync(session, new DataPageQuery(table.Id, columns, [], [], 2, null, 0));
        Assert.Equal(3, first.Count); // the page size plus one: the extra row says there is another page

        // Keyset: after the second row (id 2) only the third one is left.
        var afterKey = first[1][0];
        var next = await BrowseAsync(session, new DataPageQuery(table.Id, columns, [], [], 2, [afterKey], 0));
        Assert.Single(next);
        Assert.Equal("gamma", next[0][1]);

        // Offset with another sort: pages of 2 and 1 cover the three rows once each.
        var sort = new[] { new BrowseSort(columns.First(c => !c.IsPrimaryKey).Name, Descending: true) };
        var page1 = await BrowseAsync(session, new DataPageQuery(table.Id, columns, sort, [], 2, null, 0));
        var page2 = await BrowseAsync(session, new DataPageQuery(table.Id, columns, sort, [], 2, null, 2));
        Assert.Equal(["gamma", "beta", "alpha"], page1.Take(2).Concat(page2).Select(r => (string)r[1]!));
        Assert.NotNull(key);
    }

    [Fact]
    public async Task Browse_FiltersAreParameters_AndLikePatternsAreEscaped()
    {
        var session = await OpenAsync(readOnly: true);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;
        var columns = (await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.Id, DatabaseObjectKind.Column, null, 100, null), Ct)).Value
            .Select(c => new BrowseColumn(c.Name, c.IsPrimaryKey == true, c.Name.Equals("id", StringComparison.OrdinalIgnoreCase) ? BrowseValueKind.Integer : BrowseValueKind.Text))
            .ToArray();
        var nameColumn = columns.First(c => !c.IsPrimaryKey).Name;

        async Task<int> CountAsync(BrowseOperator op, object? value) =>
            (await BrowseAsync(session, new DataPageQuery(table.Id, columns, [], [new BrowseFilter(nameColumn, op, value)], 10, null, 0))).Count;

        Assert.Equal(1, await CountAsync(BrowseOperator.Equals, "beta"));
        Assert.Equal(1, await CountAsync(BrowseOperator.Contains, "ph"));
        Assert.Equal(3, await CountAsync(BrowseOperator.Contains, "a"));
        Assert.Equal(1, await CountAsync(BrowseOperator.StartsWith, "g"));
        Assert.Equal(0, await CountAsync(BrowseOperator.Contains, "%"));
        Assert.Equal(0, await CountAsync(BrowseOperator.Contains, "_"));
        Assert.Equal(0, await CountAsync(BrowseOperator.Equals, "x' OR '1'='1"));
        Assert.Equal(0, await CountAsync(BrowseOperator.IsNull, null));
        Assert.Equal(3, await CountAsync(BrowseOperator.IsNotNull, null));
    }

    [Fact]
    public async Task Edit_InsertUpdateDelete_AffectExactlyOneRow_AndAreVisible()
    {
        var session = await OpenAsync(readOnly: false);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;
        var columns = (await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.Id, DatabaseObjectKind.Column, null, 100, null), Ct)).Value;
        var key = columns.First(c => c.IsPrimaryKey == true);
        var name = columns.First(c => c.IsPrimaryKey != true);
        var target = new DataEditTarget(table.Id, [.. columns.Select(c => c.Name)], [key.Name]);

        async Task<long> AffectedAsync(Result<DatabaseCommand> built)
        {
            Assert.True(built.IsSuccess, built.Error?.Message);
            var run = await Connector.QueryExecutor.ExecuteAsync(session, built.Value, null, Ct);
            Assert.True(run.IsSuccess, run.Error?.Message);
            return run.Value.RowsAffected ?? -1;
        }

        // The key is left out: every connector's contract table generates it (identity, sequence, rowid).
        Assert.Equal(1, await AffectedAsync(Connector.DataEditor.BuildInsert(target, [new EditValue(name.Name, "it's new")])));
        var literals = Connector.LiteralFormatter;
        var from = " FROM " + literals.QuoteObject(table.Id);
        async Task<IReadOnlyList<object?>> ReadAsync(string select)
        {
            var read = await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(select, new Dictionary<string, object?>(), null, true), null, Ct);
            Assert.True(read.IsSuccess, read.Error?.Message);
            return await read.Value.ResultSets[0].Rows.FirstAsync(Ct);
        }

        var id = Convert.ToInt64((await ReadAsync("SELECT MAX(" + literals.QuoteIdentifier(key.Name) + ")" + from))[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(1, await AffectedAsync(Connector.DataEditor.BuildUpdate(target, [new EditValue(name.Name, "changed")], [id])));
        var nameSql = "SELECT " + literals.QuoteIdentifier(name.Name) + from + " WHERE " + literals.QuoteIdentifier(key.Name) + " = " + id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("changed", (await ReadAsync(nameSql))[0]);

        // Someone else wrote in between: the value read before no longer holds, and nothing is overwritten (ADR-MDA-094).
        Assert.Equal(0, await AffectedAsync(Connector.DataEditor.BuildUpdate(
            target, [new EditValue(name.Name, "mine")], [id], [new EditValue(name.Name, "what I had read")])));
        Assert.Equal("changed", (await ReadAsync(nameSql))[0]);
        Assert.Equal(1, await AffectedAsync(Connector.DataEditor.BuildUpdate(
            target, [new EditValue(name.Name, "changed")], [id], [new EditValue(name.Name, "changed")])));
        Assert.Equal(0, await AffectedAsync(Connector.DataEditor.BuildUpdate(target, [new EditValue(name.Name, "x")], [id + 1000])));
        Assert.Equal(1, await AffectedAsync(Connector.DataEditor.BuildDelete(target, [id])));
        Assert.Equal(0, await AffectedAsync(Connector.DataEditor.BuildDelete(target, [id])));
    }

    [Fact]
    public async Task RowKey_ComesFromAUniqueNotNullIndex_WhenThereIsNoPrimaryKey()
    {
        var session = await OpenAsync(readOnly: false);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;
        Assert.True(RelationalObjectId.TryParse(table.Id, out var existing));
        var schemaParts = existing!.Parts.Take(existing.Parts.Count - 1).ToArray();
        Assert.SkipWhen(schemaParts.Length == 0, "The connector has no schema to create tables in (object IDs of tables have a single part).");
        var schema = RelationalObjectId.Create(DatabaseObjectKind.Schema, schemaParts).Value;
        var created = RelationalObjectId.Create(DatabaseObjectKind.Table, [.. schemaParts, "rowkey_items"]);

        async Task RunAsync(AdminActionRequest request)
        {
            var script = Connector.AdminActions.Build(request);
            Assert.True(script.IsSuccess, script.Error?.Message);
            var run = await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(script.Value.Text, new Dictionary<string, object?>(), 60, false), null, Ct);
            Assert.True(run.IsSuccess, script.Value.Text + " -> " + run.Error?.Message);
        }

        async Task<string[]> KeyColumnsAsync()
        {
            var children = await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(created.Value, DatabaseObjectKind.Column, null, 100, null), Ct);
            Assert.True(children.IsSuccess, children.Error?.Message);
            return [.. children.Value.Where(c => c.IsRowKey).Select(c => c.Name)];
        }

        await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.CreateTable, schema, "rowkey_items",
            [new AdminColumnSpec("a", AdminColumnType.Integer, Nullable: false), new AdminColumnSpec("b", AdminColumnType.Integer, Nullable: false), new AdminColumnSpec("c", AdminColumnType.Integer)]));
        Assert.Empty(await KeyColumnsAsync());

        await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.CreateIndex, created.Value, "rowkey_nullable", IndexColumns: ["c"], Unique: true));
        Assert.Empty(await KeyColumnsAsync());

        await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.CreateIndex, created.Value, "rowkey_two", IndexColumns: ["a", "b"], Unique: true));
        Assert.Equal(["a", "b"], await KeyColumnsAsync());

        await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.CreateIndex, created.Value, "rowkey_one", IndexColumns: ["b"], Unique: true));
        Assert.Equal(["b"], await KeyColumnsAsync());

        await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.DropTable, created.Value));
    }

    /// <summary>Catalog folders that need a privilege the test user may not have.</summary>
    protected virtual IReadOnlyList<CatalogFolderKind> CatalogFoldersThatNeedPrivilege => [];

    [Fact]
    public async Task Catalog_EveryFolderAnswers_AndItsObjectsHaveNamesAndDistinctKeys()
    {
        Assert.SkipWhen(Connector.Catalog is null, "The connector has no catalog folders.");
        var session = await OpenAsync(readOnly: true);
        var failures = new List<string>();
        foreach (var folder in Connector.Catalog.Folders)
        {
            var read = await Connector.Catalog.ListAsync(session, folder.Kind, Ct);
            if (read.IsFailure)
            {
                if (!CatalogFoldersThatNeedPrivilege.Contains(folder.Kind))
                {
                    failures.Add($"{folder.Kind}: {read.Error!.Message}");
                }

                continue;
            }

            var items = read.Value.Items;
            if (items.Any(i => i.Name.Length == 0))
            {
                failures.Add($"{folder.Kind}: an object without a name");
            }

            if (items.Select(i => i.Key).Distinct(StringComparer.Ordinal).Count() != items.Count)
            {
                failures.Add($"{folder.Kind}: repeated keys");
            }

            if (items.Count > 0)
            {
                var definition = await Connector.Catalog.GetDefinitionAsync(session, folder.Kind, items[0], Ct);
                if (definition.IsFailure && !CatalogFoldersThatNeedPrivilege.Contains(folder.Kind))
                {
                    failures.Add($"{folder.Kind} definition: {definition.Error!.Message}");
                }
            }
        }

        Assert.Empty(failures);
    }

    [Fact]
    public async Task Metadata_TheIndexFolderListsTheSameIndexesAsTheTables_AndOnlyWhenAsked()
    {
        Assert.SkipUnless(Connector.Descriptor.Family == "Relational", "The index is created with the administrative actions.");
        var session = await OpenAsync(readOnly: false);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;

        // Oracle and Db2 store unquoted names in upper case: index the column as the server spells it.
        var column = (await ReadAsync(table.Id, DatabaseObjectKind.Column))
            .Single(c => c.Name.Equals("name", StringComparison.OrdinalIgnoreCase)).Name;

        async Task RunAsync(AdminActionKind kind)
        {
            var script = Connector.AdminActions.Build(new AdminActionRequest(
                Guid.Empty, kind, table.Id, "contract_folder_ix", IndexColumns: kind == AdminActionKind.CreateIndex ? [column] : null));
            Assert.True(script.IsSuccess, script.Error?.Message);
            var run = await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(script.Value.Text, new Dictionary<string, object?>(), 60, false), null, Ct);
            Assert.True(run.IsSuccess, script.Value.Text + " -> " + run.Error?.Message);
        }

        async Task<IReadOnlyList<DatabaseObject>> ReadAsync(string? parent, DatabaseObjectKind? kind)
        {
            var read = await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(parent, kind, null, 1000, null), Ct);
            Assert.True(read.IsSuccess, read.Error?.Message);
            return read.Value;
        }

        await RunAsync(AdminActionKind.CreateIndex);
        try
        {
            var underTable = (await ReadAsync(table.Id, DatabaseObjectKind.Index))
                .Single(i => i.Name.Equals("contract_folder_ix", StringComparison.OrdinalIgnoreCase));
            var inFolder = (await ReadAsync(table.ParentId, DatabaseObjectKind.Index)).Single(i => i.Id == underTable.Id);

            Assert.Equal(underTable.ParentId, inFolder.ParentId);
            Assert.Equal(table.Name, inFolder.Properties[DatabaseObject.TableProperty]);
            Assert.Equal(table.Name, underTable.Properties[DatabaseObject.TableProperty]);
            Assert.DoesNotContain(await ReadAsync(table.ParentId, null), o => o.Kind == DatabaseObjectKind.Index);
        }
        finally
        {
            await RunAsync(AdminActionKind.DropIndex);
        }
    }

    /// <summary>A user data type the connector can create, read back and script; <c>null</c> when the test has none.</summary>
    protected virtual (string Create, string Drop, string Name, string Script)? DataTypeSample => null;

    [Fact]
    public async Task Metadata_EveryFolderReadOnItsOwnAnswers_AndOnlyWhenAsked()
    {
        var folders = new[] { (SchemaFolder.DataTypes, DatabaseObjectKind.DataType), (SchemaFolder.Aggregates, DatabaseObjectKind.Aggregate), (SchemaFolder.Packages, DatabaseObjectKind.Package), (SchemaFolder.Synonyms, DatabaseObjectKind.Synonym) }
            .Where(f => Connector.SchemaFolders.Contains(f.Item1)).ToArray();
        Assert.SkipWhen(folders.Length == 0, "The connector has no folder read on its own.");
        var session = await OpenAsync(readOnly: false);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;

        async Task<IReadOnlyList<DatabaseObject>> ReadAsync(DatabaseObjectKind? kind)
        {
            var read = await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.ParentId, kind, null, 1000, null), Ct);
            Assert.True(read.IsSuccess, read.Error?.Message);
            return read.Value;
        }

        foreach (var (_, kind) in folders)
        {
            Assert.All(await ReadAsync(kind), o => Assert.Equal(kind, o.Kind));
        }

        Assert.DoesNotContain(await ReadAsync(null), o => o.Kind is DatabaseObjectKind.DataType or DatabaseObjectKind.Aggregate or DatabaseObjectKind.Package or DatabaseObjectKind.Synonym);
    }

    [Fact]
    public async Task Metadata_AUserDataTypeShowsInItsFolderAndHasAScript()
    {
        Assert.SkipWhen(DataTypeSample is null, "No data type sample for this connector.");
        var sample = DataTypeSample!.Value;
        var session = await OpenAsync(readOnly: false);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;

        async Task RunAsync(string sql)
        {
            var run = await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(sql, new Dictionary<string, object?>(), 60, false), null, Ct);
            Assert.True(run.IsSuccess, sql + " -> " + run.Error?.Message);
        }

        await RunAsync(sample.Create);
        try
        {
            var read = await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.ParentId, DatabaseObjectKind.DataType, null, 1000, null), Ct);
            Assert.True(read.IsSuccess, read.Error?.Message);
            var type = read.Value.Single(t => t.Name == sample.Name);
            var script = await Connector.MetadataProvider.GetCreateScriptAsync(session, type.Id, Ct);
            Assert.True(script.IsSuccess, script.Error?.Message);
            Assert.Contains(sample.Script, script.Value, StringComparison.Ordinal);
        }
        finally
        {
            await RunAsync(sample.Drop);
        }
    }

    /// <summary>
    /// A trigger on <c>contract_items</c>, or a synonym of it, that the connector reads back and scripts; <c>null</c> when
    /// the test has none.
    /// </summary>
    protected virtual (string Create, string Drop, string Name, string Script)? TriggerSample => null;

    /// <inheritdoc cref="TriggerSample"/>
    protected virtual (string Create, string Drop, string Name, string Script)? SynonymSample => null;

    [Fact]
    public Task Metadata_ATriggerShowsInTheFolderOfTriggersAndUnderItsTable() => ShowsInItsFolderAsync(TriggerSample, DatabaseObjectKind.Trigger);

    [Fact]
    public Task Metadata_ASynonymShowsInItsFolderAndHasAScript() => ShowsInItsFolderAsync(SynonymSample, DatabaseObjectKind.Synonym);

    private async Task ShowsInItsFolderAsync((string Create, string Drop, string Name, string Script)? optional, DatabaseObjectKind kind)
    {
        Assert.SkipWhen(optional is null, $"No {kind} sample for this connector.");
        var sample = optional!.Value;
        var session = await OpenAsync(readOnly: false);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;

        async Task RunAsync(string sql)
        {
            var run = await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(sql, new Dictionary<string, object?>(), 60, false), null, Ct);
            Assert.True(run.IsSuccess, sql + " -> " + run.Error?.Message);
        }

        await RunAsync(sample.Create);
        try
        {
            var read = await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.ParentId, kind, null, 1000, null), Ct);
            Assert.True(read.IsSuccess, read.Error?.Message);
            var found = read.Value.Single(o => o.Name == sample.Name);
            if (kind == DatabaseObjectKind.Trigger)
            {
                Assert.Equal(table.Name, found.Properties[DatabaseObject.TableProperty]);
                var under = await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.Id, kind, null, 1000, null), Ct);
                Assert.Equal(found.Id, under.Value.Single(o => o.Name == sample.Name).Id);
            }

            var script = await Connector.MetadataProvider.GetCreateScriptAsync(session, found.Id, Ct);
            Assert.True(script.IsSuccess, script.Error?.Message);
            Assert.Contains(sample.Script, script.Value, StringComparison.Ordinal);
        }
        finally
        {
            await RunAsync(sample.Drop);
        }
    }

    /// <summary>Objects the connector drops from the explorer: what creates each one and the name the explorer shows.</summary>
    protected virtual IReadOnlyList<(DatabaseObjectKind Kind, string Name, string Create)> DroppableSamples => [];

    [Fact]
    public async Task Admin_EveryDroppableSample_IsListedAndDropped()
    {
        Assert.SkipWhen(DroppableSamples.Count == 0, "No droppable object sample for this connector.");
        var session = await OpenAsync(readOnly: false);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;

        async Task<QueryExecutionResult> RunAsync(DatabaseCommand command)
        {
            var run = await Connector.QueryExecutor.ExecuteAsync(session, command, null, Ct);
            Assert.True(run.IsSuccess, command.Text + " -> " + run.Error?.Message);
            return run.Value;
        }

        async Task<DatabaseObject?> ListedAsync(DatabaseObjectKind kind, string name)
        {
            var read = await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.ParentId, kind, null, 1000, null), Ct);
            Assert.True(read.IsSuccess, read.Error?.Message);
            return read.Value.FirstOrDefault(o => o.Kind == kind && string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var (kind, name, create) in DroppableSamples)
        {
            await RunAsync(new DatabaseCommand(create, new Dictionary<string, object?>(), 60, false));
            var found = await ListedAsync(kind, name);
            Assert.True(found is not null, $"{kind} {name} is not listed.");
            var request = new AdminActionRequest(Guid.Empty, AdminActionKind.DropObject, found!.Id);
            var provider = Connector.AdminActions;
            Assert.True(provider.CanDropObject(kind), kind.ToString());
            BuildingBlocks.Result<AdminScript> script;
            if (provider.BuildTargetLookup(request) is { } lookup)
            {
                var rows = await ReadAllAsync((await RunAsync(lookup.Value)).ResultSets[0]);
                script = provider.Build(request, (string)rows.Single()[0]!);
            }
            else
            {
                script = provider.Build(request);
            }

            Assert.True(script.IsSuccess, script.Error?.Message);
            await RunAsync(new DatabaseCommand(script.Value.Text, new Dictionary<string, object?>(), 60, false));
            Assert.True(await ListedAsync(kind, name) is null, $"{kind} {name} is still there: {script.Value.Text}");
        }
    }

    [Fact]
    public async Task Admin_Sequence_IsCreatedReadAlteredAndDropped()
    {
        var provider = Connector.AdminActions;
        Assert.SkipWhen(!provider.SequenceOptions.HasFlag(SequenceOptions.Alter), "Sequences cannot be altered here.");
        var session = await OpenAsync(readOnly: false);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;

        async Task RunAsync(string sql)
        {
            var run = await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(sql, new Dictionary<string, object?>(), 60, false), null, Ct);
            Assert.True(run.IsSuccess, sql + " -> " + run.Error?.Message);
        }

        var create = new AdminActionRequest(Guid.Empty, AdminActionKind.CreateSequence, table.ParentId ?? string.Empty, "MDA_FORM_SEQ")
        {
            Sequence = new SequenceSpec(Start: 1, Increment: 2),
        };
        await RunAsync(provider.Build(create).Value.Text);
        var listed = await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.ParentId, DatabaseObjectKind.Sequence, null, 1000, null), Ct);
        var sequence = listed.Value.Single(o => o.Name == "MDA_FORM_SEQ");
        try
        {
            await RunAsync(provider.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.AlterSequence, sequence.Id) { Sequence = new SequenceSpec(Increment: 5) }).Value.Text);
            var read = provider.BuildSequenceRead(sequence.Id)!.Value;
            var run = await Connector.QueryExecutor.ExecuteAsync(session, read, null, Ct);
            Assert.True(run.IsSuccess, run.Error?.Message);
            var row = (await ReadAllAsync(run.Value.ResultSets[0])).Single();
            Assert.Equal(5m, Convert.ToDecimal(row[1], System.Globalization.CultureInfo.InvariantCulture));
        }
        finally
        {
            await RunAsync(provider.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.DropObject, sequence.Id)).Value.Text);
        }
    }

    /// <summary>
    /// Two packages the connector reads back and scripts: one with a specification and a body, one with only the
    /// specification. <c>null</c> when the connector has no packages.
    /// </summary>
    protected virtual PackageSample? Packages => null;

    /// <summary>The statements of <see cref="Packages"/> and the splitter dialect their scripts run with.</summary>
    protected sealed record PackageSample(
        string[] Create, string[] Drop, string WithBody, string SpecificationOnly, string SpecificationText, string BodyText, string Dialect);

    [Fact]
    public async Task Metadata_APackageShowsInItsFolderAndItsScriptRunsAgain()
    {
        Assert.SkipWhen(Packages is null, "No package sample for this connector.");
        var sample = Packages!;
        var session = await OpenAsync(readOnly: false);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;

        async Task RunAsync(string sql)
        {
            var run = await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(sql, new Dictionary<string, object?>(), 60, false), null, Ct);
            Assert.True(run.IsSuccess, sql + " -> " + run.Error?.Message);
        }

        async Task<string> ScriptAsync(string name)
        {
            var read = await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.ParentId, DatabaseObjectKind.Package, null, 1000, null), Ct);
            Assert.True(read.IsSuccess, read.Error?.Message);
            var package = read.Value.Single(p => p.Name == name);
            var script = await Connector.MetadataProvider.GetCreateScriptAsync(session, package.Id, Ct);
            Assert.True(script.IsSuccess, script.Error?.Message);
            return script.Value;
        }

        foreach (var sql in sample.Create)
        {
            await RunAsync(sql);
        }

        try
        {
            var both = await ScriptAsync(sample.WithBody);
            Assert.Contains(sample.SpecificationText, both, StringComparison.Ordinal);
            Assert.Contains(sample.BodyText, both, StringComparison.Ordinal);
            Assert.DoesNotContain("PACKAGE BODY", await ScriptAsync(sample.SpecificationOnly), StringComparison.Ordinal);

            // The script, split the way the editor splits it, creates the package again.
            using var sqlServices = new ServiceCollection().AddMdaSql().BuildServiceProvider();
            var statements = sqlServices.GetRequiredService<IStatementSplitter>().Split(sample.Dialect, both).Statements;
            Assert.Equal(2, statements.Count);
            foreach (var sql in sample.Drop)
            {
                await RunAsync(sql);
            }

            foreach (var statement in statements)
            {
                await RunAsync(both.Substring(statement.Start, statement.Length));
            }

            Assert.Contains(sample.BodyText, await ScriptAsync(sample.WithBody), StringComparison.Ordinal);
        }
        finally
        {
            foreach (var sql in sample.Drop)
            {
                await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(sql, new Dictionary<string, object?>(), 60, false), null, Ct);
            }
        }
    }

    [Fact]
    public async Task Admin_CreateIndexRenameTruncateAndDrop_RunInOrder()
    {
        var session = await OpenAsync(readOnly: false);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;
        Assert.True(RelationalObjectId.TryParse(table.Id, out var existing));
        var schemaParts = existing!.Parts.Take(existing.Parts.Count - 1).ToArray();
        Assert.SkipWhen(schemaParts.Length == 0, "The connector has no schema to create tables in (object IDs of tables have a single part).");
        var schema = RelationalObjectId.Create(DatabaseObjectKind.Schema, schemaParts).Value;
        RelationalObjectId TableOf(string name) => RelationalObjectId.Create(DatabaseObjectKind.Table, [.. schemaParts, name]);

        async Task RunAsync(AdminActionRequest request)
        {
            var script = Connector.AdminActions.Build(request);
            Assert.True(script.IsSuccess, script.Error?.Message);
            var run = await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(script.Value.Text, new Dictionary<string, object?>(), 60, false), null, Ct);
            Assert.True(run.IsSuccess, script.Value.Text + " -> " + run.Error?.Message);
        }

        async Task<long> CountAsync(RelationalObjectId id)
        {
            var read = await Connector.QueryExecutor.ExecuteAsync(
                session, new DatabaseCommand("SELECT COUNT(*) FROM " + Connector.LiteralFormatter.QuoteObject(id.Value), new Dictionary<string, object?>(), null, true), null, Ct);
            Assert.True(read.IsSuccess, read.Error?.Message);
            return Convert.ToInt64((await read.Value.ResultSets[0].Rows.FirstAsync(Ct))[0], System.Globalization.CultureInfo.InvariantCulture);
        }

        var created = TableOf("adm_items");
        await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.CreateTable, schema, "adm_items",
            [new AdminColumnSpec("id", AdminColumnType.Integer, PrimaryKey: true), new AdminColumnSpec(OddColumn, AdminColumnType.Text, Length: 50, Nullable: false), new AdminColumnSpec("price", AdminColumnType.Decimal, Precision: 10, Scale: 2)]));
        Assert.Equal(0, await CountAsync(created));

        var target = new DataEditTarget(created.Value, ["id", OddColumn, "price"], ["id"]);
        var insert = Connector.DataEditor.BuildInsert(target, [new EditValue("id", 1L), new EditValue(OddColumn, "a"), new EditValue("price", 1.5m)]);
        Assert.True((await Connector.QueryExecutor.ExecuteAsync(session, insert.Value, null, Ct)).IsSuccess);
        Assert.Equal(1, await CountAsync(created));

        // A key column may be changed; the row is still named by the key it had (ADR-MDA-094).
        var rekey = Connector.DataEditor.BuildUpdate(target, [new EditValue("id", 2L)], [1L]);
        var rekeyed = await Connector.QueryExecutor.ExecuteAsync(session, rekey.Value, null, Ct);
        Assert.True(rekeyed.IsSuccess, rekeyed.Error?.Message);
        Assert.Equal(1, rekeyed.Value.RowsAffected);

        await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.CreateIndex, created.Value, "adm_ix", IndexColumns: [OddColumn], Unique: true));
        await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.DropIndex, created.Value, "adm_ix"));
        await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.RenameTable, created.Value, "adm_items2"));
        var renamed = TableOf("adm_items2");
        Assert.Equal(1, await CountAsync(renamed));
        if (Connector.AdminActions.SupportsVacuumTable)
        {
            await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.VacuumTable, renamed.Value));
        }

        if (Connector.AdminActions.SupportsVacuumDatabase)
        {
            await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.VacuumDatabase, string.Empty));
        }

        Assert.Equal(1, await CountAsync(renamed));
        await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.TruncateTable, renamed.Value));
        Assert.Equal(0, await CountAsync(renamed));
        await RunAsync(new AdminActionRequest(Guid.Empty, AdminActionKind.DropTable, renamed.Value));

        var gone = await Connector.QueryExecutor.ExecuteAsync(
            session, new DatabaseCommand("SELECT COUNT(*) FROM " + Connector.LiteralFormatter.QuoteObject(renamed.Value), new Dictionary<string, object?>(), null, true), null, Ct);
        Assert.True(gone.IsFailure);
    }

    [Fact]
    public async Task TableDesigner_CreatesATableThatTheSchemaReaderSees()
    {
        var profile = Connector.AdminActions.DesignerProfile;
        if (profile is null || !profile.TableComment)
        {
            return;
        }

        var session = await OpenAsync(readOnly: false);
        var type = Connector.Descriptor.Id is "oracle" ? "NUMBER" : "INTEGER";
        var items = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;
        Assert.True(RelationalObjectId.TryParse(items.Id, out var existing));
        var table = new SchemaTable(
            existing!.Parts.Count > 1 ? existing.Parts[^2] : null, "designed_items",
            [new SchemaColumn("id", type, null, null, null, null, false, null, false), new SchemaColumn("size_of", type, null, null, null, null, true, "1", false)],
            new SchemaKey(null, ["id"]), [], [], [new SchemaIndex("ix_designed", ["size_of"], false)], []);
        var design = new DesignTableChange(table, "contract", new Dictionary<string, string> { ["id"] = "key" }, Strict: false);

        var script = Connector.AdminActions.BuildSchemaScript(design, Connector.Descriptor.Id);
        Assert.True(script.IsSuccess, script.Error?.Message);
        Assert.False(script.Value.HasBlockingNotes);
        foreach (var statement in script.Value.Statements)
        {
            var run = await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(statement.Text, new Dictionary<string, object?>(), 60, false), null, Ct);
            Assert.True(run.IsSuccess, statement.Text + " -> " + run.Error?.Message);
        }
    }

    [Fact]
    public async Task Edit_InATransaction_CanBeUndone()
    {
        var session = await OpenAsync(readOnly: false);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;
        var columns = (await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.Id, DatabaseObjectKind.Column, null, 100, null), Ct)).Value;
        var key = columns.First(c => c.IsPrimaryKey == true);
        var target = new DataEditTarget(table.Id, [.. columns.Select(c => c.Name)], [key.Name]);

        Assert.True((await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct)).IsSuccess);
        var deleted = await Connector.QueryExecutor.ExecuteAsync(session, Connector.DataEditor.BuildDelete(target, [1L]).Value, null, Ct);
        Assert.Equal(1, deleted.Value.RowsAffected);
        Assert.True((await session.RollbackAsync(Ct)).IsSuccess);

        var count = await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(CountItemsSql, new Dictionary<string, object?>(), null, true), null, Ct);
        Assert.Equal(3L, Convert.ToInt64((await count.Value.ResultSets[0].Rows.FirstAsync(Ct))[0], System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Stream_DeliversEveryRowInOrder_AndStopsWhenTheSinkAsks()
    {
        var session = await OpenAsync(readOnly: true);
        var table = (await FindAsync(Connector.MetadataProvider, session, null, DatabaseObjectKind.Table, "contract_items", depth: 0))!;
        var columns = (await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(table.Id, DatabaseObjectKind.Column, null, 100, null), Ct)).Value
            .Select(c => new BrowseColumn(c.Name, c.IsPrimaryKey == true, c.Name.Equals("id", StringComparison.OrdinalIgnoreCase) ? BrowseValueKind.Integer : BrowseValueKind.Text))
            .ToArray();
        var built = Connector.DataBrowser.BuildReadAllCommand(new DataPageQuery(table.Id, columns, [], [], 1, null, 0));
        Assert.True(built.IsSuccess, built.Error?.Message);

        var all = new CollectingSink();
        var streamed = await Connector.StreamingExecutor.StreamAsync(session, built.Value, all, Ct);
        Assert.True(streamed.IsSuccess, streamed.Error?.Message);
        Assert.Equal(3, streamed.Value.Rows);
        Assert.False(streamed.Value.Stopped);
        Assert.Equal(columns.Length, all.Columns.Count);
        Assert.Equal(["alpha", "beta", "gamma"], all.Rows.Select(r => (string)r[1]!));

        var one = new CollectingSink { StopAfter = 1 };
        var stopped = await Connector.StreamingExecutor.StreamAsync(session, built.Value, one, Ct);
        Assert.True(stopped.IsSuccess, stopped.Error?.Message);
        Assert.True(stopped.Value.Stopped);
        Assert.Single(one.Rows);

        // The session is still usable after a stopped stream.
        var count = await Connector.QueryExecutor.ExecuteAsync(session, new DatabaseCommand(CountItemsSql, new Dictionary<string, object?>(), null, true), null, Ct);
        Assert.True(count.IsSuccess, count.Error?.Message);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("o'k")]
    [InlineData("back\\slash")]
    [InlineData("tab\there")]
    [InlineData("acentuação ünï")]
    [InlineData("100%_done")]
    public async Task Literal_OfAString_ReadsBackAsTheSameString(string value)
    {
        var session = await OpenAsync(readOnly: true);
        var literal = Connector.LiteralFormatter.FormatLiteral(value, out var warning);
        Assert.Null(warning);

        var result = await Connector.QueryExecutor.ExecuteAsync(
            session, new DatabaseCommand("SELECT " + literal + LiteralSelectSuffix, new Dictionary<string, object?>(), null, true), null, Ct);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var row = await result.Value.ResultSets[0].Rows.FirstAsync(Ct);
        Assert.Equal(value, row[0]);
    }

    private sealed class CollectingSink : IRowSink
    {
        public IReadOnlyList<ColumnDefinition> Columns { get; private set; } = [];

        public List<object?[]> Rows { get; } = [];

        public int StopAfter { get; init; } = int.MaxValue;

        public ValueTask BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
        {
            Columns = columns;
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> WriteRowAsync(object?[] row, CancellationToken cancellationToken)
        {
            Rows.Add((object?[])row.Clone());
            return ValueTask.FromResult(Rows.Count < StopAfter);
        }
    }

    private async Task<List<IReadOnlyList<object?>>> BrowseAsync(IDatabaseSession session, DataPageQuery query)
    {
        var command = Connector.DataBrowser.BuildPageCommand(query);
        Assert.True(command.IsSuccess, command.Error?.Message);
        var executed = await Connector.QueryExecutor.ExecuteAsync(session, command.Value, null, Ct);
        Assert.True(executed.IsSuccess, executed.Error?.Message);
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in executed.Value.ResultSets[0].Rows.WithCancellation(Ct))
        {
            rows.Add(row);
        }

        return rows;
    }

    [Fact]
    public async Task Metadata_RespectsPageSizeAndRejectsBadParent()
    {
        var session = await OpenAsync(readOnly: true);

        var roots = (await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery(null, null, null, 1, null), Ct)).Value;
        Assert.Single(roots);

        var bad = await Connector.MetadataProvider.GetChildrenAsync(session, new MetadataQuery("\u0000not-an-id", null, null, 10, null), Ct);
        Assert.False(bad.IsCancelled);
        Assert.True(bad.IsFailure, "An id that no provider wrote must be refused, not answered with an empty list.");
    }

    /// <summary>Creates the context of the seeded database.</summary>
    protected ConnectionContext Context(bool readOnly) =>
        new(ConnectionId.New(), new ConnectorId(Connector.Descriptor.Id), EnvironmentKind.Local, readOnly, null);

    /// <summary>Opens a session that the suite disposes after the test.</summary>
    protected async Task<IDatabaseSession> OpenAsync(bool readOnly)
    {
        var session = (await Connector.ConnectionFactory.OpenAsync(ValidOptions(readOnly), Ct)).Value;
        _sessions.Add(session);
        return session;
    }

    /// <summary>Executes a command with named parameters.</summary>
    protected Task<Result<QueryExecutionResult>> ExecuteAsync(IDatabaseSession session, string sql, params (string Name, object? Value)[] parameters) =>
        Connector.QueryExecutor.ExecuteAsync(session, Command(sql, parameters), null, Ct);

    /// <summary>Reads every row of a result set.</summary>
    protected static async Task<List<IReadOnlyList<object?>>> ReadAllAsync(QueryResultSet set)
    {
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in set.Rows.WithCancellation(Ct))
        {
            rows.Add(row);
        }

        return rows;
    }

    private static DatabaseCommand Command(string sql, params (string Name, object? Value)[] parameters) =>
        new(sql, parameters.ToDictionary(p => p.Name, p => p.Value), TimeoutSeconds: 30, IsReadOnlyIntent: false);

    private static void AssertNoCanary(Error error)
    {
        Assert.DoesNotContain(CanarySecret, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(CanarySecret, error.Detail ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain(CanarySecret, error.ToString(), StringComparison.Ordinal);
    }

    private async Task<long> CountAsync(IDatabaseSession session)
    {
        var result = (await ExecuteAsync(session, CountItemsSql)).Value;
        var value = (await ReadAllAsync(result.ResultSets.Single())).Single()[0];
        return Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<DatabaseObject?> FindAsync(
        IMetadataProvider provider, IDatabaseSession session, string? parentId, DatabaseObjectKind kind, string name, int depth)
    {
        if (depth > 3)
        {
            return null;
        }

        var children = (await provider.GetChildrenAsync(session, new MetadataQuery(parentId, null, null, 1000, null), Ct)).Value;
        var match = children.FirstOrDefault(c => c.Kind == kind && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
        {
            return match;
        }

        foreach (var child in children.Where(c => c.Kind is DatabaseObjectKind.Server or DatabaseObjectKind.Catalog or DatabaseObjectKind.Schema))
        {
            var found = await FindAsync(provider, session, child.Id, kind, name, depth + 1);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private sealed class ForeignSession : IDatabaseSession
    {
        public SessionDescriptor Descriptor { get; } =
            new(SessionId.New(), ConnectionId.New(), new ConnectorId("foreign"), "x", null, DateTimeOffset.UnixEpoch, SessionState.Open);

        public bool IsOpen => true;

        public bool InTransaction => false;

        public Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success());

        public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Success());

        public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Success());

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
