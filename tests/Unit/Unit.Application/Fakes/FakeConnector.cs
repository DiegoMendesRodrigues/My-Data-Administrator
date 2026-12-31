using System.Diagnostics.CodeAnalysis;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.UnitTests.Application.Fakes;

internal delegate Task<Result<QueryExecutionResult>> ExecuteHandler(
    DatabaseCommand command, CancellationToken cancellationToken);

internal sealed class FakeConnector : IDatabaseConnector, IConnectionFactory, IQueryExecutor, IMetadataProvider,
    ICapabilityProvider, IDataBrowseProvider, IStreamingQueryExecutor, ISqlLiteralFormatter, IDataEditProvider, IAdminActionProvider, ISchemaReader
{
    public ISchemaReader SchemaReader => this;

    /// <summary>The snapshot the schema reader returns.</summary>
    public SchemaSnapshot Schema { get; set; } = new("fake", "1.2.3", "db", [], []);

    /// <summary>The schema asked for in the last read.</summary>
    public string? LastSchemaRead { get; private set; }

    public Task<Result<SchemaSnapshot>> ReadAsync(IDatabaseSession session, string? schema, CancellationToken cancellationToken)
    {
        LastSchemaRead = schema;
        return Task.FromResult(Result<SchemaSnapshot>.Success(Schema));
    }

    public IDataEditProvider DataEditor => this;

    public IDocumentEditProvider? DocumentEditor { get; set; }

    public IKeyValueEditProvider? KeyValueEditor { get; set; }

    public IContainerAdminProvider? ContainerAdmin { get; set; }

    public IMonitoringProvider? Monitoring { get; set; }

    public ICatalogProvider? Catalog { get; set; }

    public IAccessControlProvider? AccessControl { get; set; }

    public IPlanProvider? Plans { get; set; }

    public IBackupProvider? Backup { get; set; }

    public IToolBackupProvider? ToolBackup { get; set; }

    public string? SnapshotIsolationLevel { get; set; }

    public IAdminActionProvider AdminActions => this;

    /// <summary>Builds the script of an administrative action; by default a table drop.</summary>
    public Func<MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest, Result<MyDataAdministrator.Application.Contracts.Admin.AdminScript>> OnAdminBuild { get; set; } =
        _ => new MyDataAdministrator.Application.Contracts.Admin.AdminScript("DROP TABLE \"main\".\"t\"", true, "main.t", []);

    /// <summary>The read that resolves the target of an action; by default none.</summary>
    public Func<MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest, DatabaseCommand?> OnAdminLookup { get; set; } = _ => null;

    public Result<DatabaseCommand>? BuildTargetLookup(MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest request) =>
        OnAdminLookup(request) is { } command ? Result<DatabaseCommand>.Success(command) : null;

    public Func<ISchemaChange, string, Result<SchemaScript>> OnSchemaScript { get; set; } =
        (change, _) => new SchemaScript([new SchemaScriptStatement("CREATE TABLE " + change.Table.Name, change.Table.Name, false)], []);

    public Result<SchemaScript> BuildSchemaScript(ISchemaChange change, string sourceDialect) => OnSchemaScript(change, sourceDialect);

    public Result<MyDataAdministrator.Application.Contracts.Admin.AdminScript> Build(MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest request) => OnAdminBuild(request);

    /// <summary>Every command the executor received.</summary>
    public List<DatabaseCommand> Commands { get; } = [];

    public Result<DatabaseCommand> BuildUpdate(
        DataEditTarget target, IReadOnlyList<EditValue> values, IReadOnlyList<object?> key, IReadOnlyList<EditValue>? expected = null) =>
        new DatabaseCommand("update " + string.Join(",", values.Select(v => v.Column + "=" + Convert.ToString(v.Value, System.Globalization.CultureInfo.InvariantCulture))) + " where " + string.Join(",", key), new Dictionary<string, object?>(), null, false);

    public Result<DatabaseCommand> BuildInsert(DataEditTarget target, IReadOnlyList<EditValue> values) =>
        new DatabaseCommand("insert " + string.Join(",", values.Select(v => v.Column + "=" + Convert.ToString(v.Value, System.Globalization.CultureInfo.InvariantCulture))), new Dictionary<string, object?>(), null, false);

    /// <summary>Rows per multi-row insert the fake allows; 1 keeps one command per row.</summary>
    public int InsertBatchRows { get; set; } = 1;

    public int MaxRowsPerInsert(int columnCount) => InsertBatchRows;

    public Result<DatabaseCommand> BuildInsertBatch(DataEditTarget target, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<object?>> rows) =>
        new DatabaseCommand(
            "insert " + string.Join(";", rows.Select(r => string.Join(",", columns.Select((c, i) => c + "=" + Convert.ToString(r[i], System.Globalization.CultureInfo.InvariantCulture))))),
            new Dictionary<string, object?>(), null, false);

    public Result<DatabaseCommand> BuildDelete(DataEditTarget target, IReadOnlyList<object?> key) =>
        new DatabaseCommand("delete " + string.Join(",", key), new Dictionary<string, object?>(), null, false);

    public FakeConnector(string id = "fake") =>
        Descriptor = new ConnectorDescriptor(id, "Fake", "Relational", "1.0.0", ["windows", "linux"], ["None", "ExternalIdentity"], ["region", "cloud_profile"]);

    public ConnectorDescriptor Descriptor { get; set; }

    public IConnectionFactory ConnectionFactory => this;

    public IMetadataProvider MetadataProvider => this;

    public IQueryExecutor QueryExecutor => this;

    public IDataBrowseProvider DataBrowser => this;

    /// <summary>The last page query the use case asked to build.</summary>
    public DataPageQuery? LastBrowseQuery { get; private set; }

    /// <summary>Text of the generated browse command.</summary>
    public string BrowseText { get; set; } = "select a, b from t";

    public Result<DatabaseCommand> BuildPageCommand(DataPageQuery query)
    {
        LastBrowseQuery = query;
        return new DatabaseCommand(BrowseText, new Dictionary<string, object?>(), null, true);
    }

    /// <summary>The keys of the last read by key.</summary>
    public IReadOnlyList<IReadOnlyList<object?>> LastKeys { get; private set; } = [];

    public Result<DatabaseCommand> BuildRowsByKeyCommand(DataKeyQuery query)
    {
        LastKeys = query.Keys;
        return new DatabaseCommand(BrowseText, new Dictionary<string, object?>(), null, true);
    }

    /// <summary>What turns explicit identity values on and off; none by default.</summary>
    public (DatabaseCommand? Before, DatabaseCommand? After) IdentityCommands { get; set; }

    public (DatabaseCommand? Before, DatabaseCommand? After) BuildIdentityCommands(DataEditTarget target, string column) => IdentityCommands;

    public IStreamingQueryExecutor StreamingExecutor => this;

    public ISqlLiteralFormatter LiteralFormatter => this;

    /// <summary>The last command asked to stream.</summary>
    public DatabaseCommand? LastStreamCommand { get; private set; }

    /// <summary>Columns the fake stream announces.</summary>
    public IReadOnlyList<ColumnDefinition> StreamColumns { get; set; } =
        [new ColumnDefinition("a", "int", typeof(int), false), new ColumnDefinition("b", "text", typeof(string), true)];

    /// <summary>Rows the fake stream delivers.</summary>
    public IReadOnlyList<object?[]> StreamRows { get; set; } = [[1, "x"], [2, "y"], [3, null]];

    /// <summary>Whether the stream leaves out the columns the last query did not ask for, as a database does.</summary>
    public bool StreamsOnlyWhatWasAsked { get; set; }

    /// <summary>Failure the stream returns after the first row, if any.</summary>
    public Error? StreamFailure { get; set; }

    public Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query)
    {
        LastBrowseQuery = query;
        return new DatabaseCommand(BrowseText, new Dictionary<string, object?>(), null, true);
    }

    public async Task<Result<StreamSummary>> StreamAsync(
        IDatabaseSession session, DatabaseCommand command, IRowSink sink, CancellationToken cancellationToken)
    {
        LastStreamCommand = command;
        var picked = Enumerable.Range(0, StreamColumns.Count)
            .Where(i => !StreamsOnlyWhatWasAsked || LastBrowseQuery!.Columns.Any(c => c.Name == StreamColumns[i].Name)).ToArray();
        await sink.BeginAsync([.. picked.Select(i => StreamColumns[i])], cancellationToken);
        long rows = 0;
        foreach (var source in StreamRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            object?[] row = StreamsOnlyWhatWasAsked ? [.. picked.Select(i => source[i])] : (object?[])source.Clone();
            rows++;
            if (!await sink.WriteRowAsync(row, cancellationToken))
            {
                return new StreamSummary(rows, Stopped: true);
            }

            if (StreamFailure is { } failure)
            {
                return failure;
            }
        }

        return new StreamSummary(rows, Stopped: false);
    }

    public string QuoteIdentifier(string name) => "\"" + name + "\"";

    public string? QuoteObject(string objectId) => objectId.StartsWith("table/", StringComparison.Ordinal) ? "\"" + objectId[6..] + "\"" : null;

    public string FormatLiteral(object? value, out string? warning)
    {
        warning = null;
        return value is null ? "NULL" : value is string text ? "'" + text + "'" : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!;
    }

    public ICapabilityProvider CapabilityProvider => this;

    public Result<ConnectionTestInfo> TestResult { get; set; } =
        new ConnectionTestInfo("fake-server", "1.2.3", TimeSpan.FromMilliseconds(12));

    public ConnectionOptions? LastOptions { get; private set; }

    public string? SecretSeenDuringTest { get; private set; }

    public ExecuteHandler OnExecute { get; set; } = (_, _) =>
        Task.FromResult(Result<QueryExecutionResult>.Success(
            new QueryExecutionResult([], RowsAffected: 0, TimeSpan.Zero, null)));

    public DatabaseCommand? LastCommand { get; private set; }

    /// <summary>Answers the COUNT of a table, when set; it is not recorded as a command.</summary>
    public Func<long>? CountRows { get; set; }

    public IReadOnlyList<DatabaseObject> Objects { get; set; } = [];

    /// <summary>The objects inside another one, when they are not always <see cref="Objects"/>.</summary>
    public Func<string?, IReadOnlyList<DatabaseObject>>? ChildrenOf { get; set; }

    public Task<Result<ConnectionTestInfo>> TestAsync(ConnectionOptions options, CancellationToken cancellationToken)
    {
        LastOptions = options;
        SecretSeenDuringTest = options.Secret is null ? null : new string(options.Secret.Value.Span);
        return Task.FromResult(TestResult);
    }

    public Task<Result<IDatabaseSession>> OpenAsync(ConnectionOptions options, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<QueryExecutionResult>> ExecuteAsync(
        IDatabaseSession session,
        DatabaseCommand command,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (CountRows is { } count && command.Text.StartsWith("SELECT COUNT", StringComparison.Ordinal))
        {
            return Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult(
                [new QueryResultSet([new ColumnDefinition("n", "bigint", typeof(long), false)], OneRow(count()))], null, TimeSpan.Zero, null)));
        }

        LastCommand = command;
        Commands.Add(command);
        return OnExecute(command, cancellationToken);
    }

    private static async IAsyncEnumerable<IReadOnlyList<object?>> OneRow(long value)
    {
        yield return [value];
        await Task.CompletedTask;
    }

    public Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session, MetadataQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<DatabaseObject>>.Success(ChildrenOf?.Invoke(query.ParentId) ?? Objects));

    public Task<Result<string>> GetCreateScriptAsync(
        IDatabaseSession session, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<string>.Success("CREATE TABLE t (id int);"));

    public CapabilityManifest GetManifest(ConnectionContext context) =>
        new(Descriptor.Id, Descriptor.Version, null, []);
}

internal sealed class FakeSession(SessionDescriptor descriptor) : IDatabaseSession
{
    public SessionDescriptor Descriptor { get; } = descriptor;

    public bool IsOpen { get; private set; } = true;

    public int Begins { get; private set; }

    public int Commits { get; private set; }

    public int Rollbacks { get; private set; }

    /// <summary>Whether a transaction is open, as in a real session: a second one, or ending none, is an error.</summary>
    public bool InTransaction { get; private set; }

    /// <summary>The server ends the transaction on its own.</summary>
    public void EndedByServer() => InTransaction = false;

    /// <summary>What the last transaction was asked with.</summary>
    public TransactionOptions? LastBegin { get; private set; }

    public Error? FailBeginWith { get; set; }

    /// <summary>An isolation level the server does not have.</summary>
    public string? RefusedLevel { get; set; }

    /// <summary>What happens while the commit runs.</summary>
    public Action? OnCommit { get; set; }

    /// <summary>Failure of the commit; the transaction stays open, so the caller has to undo it.</summary>
    public Error? FailCommitWith { get; set; }

    public Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken)
    {
        if (FailBeginWith is not null || InTransaction)
        {
            return Task.FromResult(Result.Failure(FailBeginWith ?? Error.Conflict("fake.transaction_open", "A transaction is already open.")));
        }

        if (options.IsolationLevel is { } level && level == RefusedLevel)
        {
            return Task.FromResult(Result.Failure(Error.Validation("fake.level", "There is no such isolation level.")));
        }

        Begins++;
        LastBegin = options;
        InTransaction = true;
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken)
    {
        // As in the real sessions, a token that is cancelled hides how the commit ended.
        OnCommit?.Invoke();
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result.Failure(Error.Cancelled));
        }

        if (FailCommitWith is not null)
        {
            return Task.FromResult(Result.Failure(FailCommitWith));
        }

        Commits++;
        return End();
    }

    public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken)
    {
        // As in the real sessions, a token that is already cancelled stops the rollback too.
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result.Failure(Error.Cancelled));
        }

        Rollbacks++;
        return End();
    }

    private Task<Result<Unit>> End()
    {
        if (!InTransaction)
        {
            return Task.FromResult(Result.Failure(Error.Conflict("fake.no_transaction", "There is no transaction.")));
        }

        InTransaction = false;
        return Task.FromResult(Result.Success());
    }

    public ValueTask DisposeAsync()
    {
        IsOpen = false;
        return ValueTask.CompletedTask;
    }
}

internal sealed class FakeConnectorRegistry(params IDatabaseConnector[] connectors) : IConnectorRegistry
{
    private readonly Dictionary<ConnectorId, IDatabaseConnector> _items =
        connectors.ToDictionary(c => new ConnectorId(c.Descriptor.Id));

    public IReadOnlyCollection<ConnectorDescriptor> GetAll() => _items.Values.Select(c => c.Descriptor).ToArray();

    public bool TryGet(ConnectorId id, [NotNullWhen(true)] out IDatabaseConnector? connector) =>
        _items.TryGetValue(id, out connector);
}

internal sealed class FakeSessionManager : ISessionManager
{
    private static readonly FakeLifetime NeverClosing = new();

    public Dictionary<SessionId, SessionHandle> Handles { get; } = [];

    public List<ConnectionId> Opened { get; } = [];

    public SessionHandle Add(
        FakeConnector connector,
        bool readOnly = false,
        params CapabilityDescriptor[] capabilities) => AddFor(ConnectionId.New(), connector, readOnly, capabilities);

    /// <summary>Environment given to the sessions that are added next.</summary>
    public EnvironmentKind Environment { get; set; } = EnvironmentKind.Test;

    /// <summary>Lifetime given to the sessions that are added next; null is one that never closes.</summary>
    public FakeLifetime? Lifetime { get; set; }

    public SessionHandle AddFor(
        ConnectionId connectionId,
        FakeConnector connector,
        bool readOnly = false,
        params CapabilityDescriptor[] capabilities)
    {
        var descriptor = new SessionDescriptor(
            SessionId.New(), connectionId, new ConnectorId(connector.Descriptor.Id), "fake-server", "1.2.3",
            DateTimeOffset.UnixEpoch, SessionState.Open);
        var handle = new SessionHandle
        {
            Session = new FakeSession(descriptor),
            Context = new ConnectionContext(
                connectionId, descriptor.ConnectorId, Environment, readOnly, null),
            Capabilities = new CapabilityManifest(connector.Descriptor.Id, "1.0.0", "1.2.3", capabilities),
            Connector = connector,
            Lifetime = Lifetime ?? NeverClosing,
        };
        Handles.Add(descriptor.SessionId, handle);
        return handle;
    }

    public Task<Result<SessionHandle>> OpenAsync(ConnectionId connectionId, string? database, CancellationToken cancellationToken)
    {
        Opened.Add(connectionId);
        var handle = Add(new FakeConnector());
        return Task.FromResult(Result<SessionHandle>.Success(handle));
    }

    /// <summary>Times the settings of a session were asked for a driver operation.</summary>
    public int OptionReads { get; private set; }

    public Task<Result<Unit>> WithConnectionOptionsAsync(
        SessionId sessionId, Func<ConnectionOptions, Task<Result<Unit>>> use, CancellationToken cancellationToken)
    {
        OptionReads++;
        return use(new ConnectionOptions("server", "db", null, null, false, false, TimeSpan.FromSeconds(1), new Dictionary<string, string>()));
    }

    public Task<Result<Unit>> CloseAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(Handles.Remove(sessionId)
            ? Result.Success()
            : Result.Failure(Error.NotFound("session.not_found", "Missing.")));

    // Like the real manager: a session whose connection was lost stays in the list and is not given to anyone.
    public bool TryGet(SessionId sessionId, [NotNullWhen(true)] out SessionHandle? handle) =>
        Handles.TryGetValue(sessionId, out handle) && handle.Session.IsOpen;

    public IReadOnlyCollection<SessionDescriptor> GetActiveSessions() =>
        Handles.Values.Select(h => h.Session.Descriptor).ToArray();
}

/// <summary>A session lifetime that a test can close while an operation runs.</summary>
internal sealed class FakeLifetime : ISessionLifetime
{
    private readonly CancellationTokenSource _closing = new();
    private int _active;

    public CancellationToken Closing => _closing.Token;

    /// <summary>Operations that began and did not end; a use case must always leave it at zero.</summary>
    public int Active => Volatile.Read(ref _active);

    public void Close() => _closing.Cancel();

    public bool TryBeginOperation([NotNullWhen(true)] out IDisposable? operation)
    {
        operation = null;
        if (_closing.IsCancellationRequested)
        {
            return false;
        }

        Interlocked.Increment(ref _active);
        operation = new Ending(this);
        return true;
    }

    private sealed class Ending(FakeLifetime owner) : IDisposable
    {
        private int _ended;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _ended, 1) == 0)
            {
                Interlocked.Decrement(ref owner._active);
            }
        }
    }
}

/// <summary>A planner that returns what the test set up and records what it was asked.</summary>
internal sealed class FakePlanner : MyDataAdministrator.Application.Abstractions.Schema.ISchemaPlanner
{
    public MyDataAdministrator.Application.Contracts.Schema.SchemaChangePlan Create { get; set; } = new([], []);

    public MyDataAdministrator.Application.Contracts.Schema.SchemaComparison Comparison { get; set; } = new([], new([], []));

    public (MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot Desired, MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot Current)? LastCompare { get; private set; }

    public MyDataAdministrator.Application.Contracts.Schema.SchemaChangePlan PlanCreate(MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot model) => Create;

    public MyDataAdministrator.Application.Contracts.Schema.SchemaComparison Compare(
        MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot desired, MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot current, bool keepExtraTables = false)
    {
        LastCompare = (desired, current);
        return Comparison;
    }
}

/// <summary>Credential source that only reads the stored password, as before the cloud identities.</summary>
internal sealed class StoreCredentialSource(ISecretStore secrets) : ICredentialSource
{
    public async Task<Result<SecretLease?>> AcquireAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        if (profile.Secret is null)
        {
            return Result<SecretLease?>.Success(null);
        }

        var acquired = await secrets.AcquireAsync(profile.Secret, cancellationToken);
        return acquired.IsFailure ? acquired.Error : Result<SecretLease?>.Success(acquired.Value);
    }
}
