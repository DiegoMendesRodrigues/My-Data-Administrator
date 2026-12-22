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
    ICapabilityProvider, ITypeMapper, IDataBrowseProvider, IStreamingQueryExecutor, ISqlLiteralFormatter, IDataEditProvider, IAdminActionProvider, ISchemaReader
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

    public IMonitoringProvider? Monitoring { get; set; }

    public IBackupProvider? Backup { get; set; }

    public IAdminActionProvider AdminActions => this;

    /// <summary>Builds the script of an administrative action; by default a table drop.</summary>
    public Func<MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest, Result<MyDataAdministrator.Application.Contracts.Admin.AdminScript>> OnAdminBuild { get; set; } =
        _ => new MyDataAdministrator.Application.Contracts.Admin.AdminScript("DROP TABLE \"main\".\"t\"", true, "main.t", []);

    public Func<ISchemaChange, string, Result<SchemaScript>> OnSchemaScript { get; set; } =
        (change, _) => new SchemaScript([new SchemaScriptStatement("CREATE TABLE " + change.Table.Name, change.Table.Name, false)], []);

    public Result<SchemaScript> BuildSchemaScript(ISchemaChange change, string sourceDialect) => OnSchemaScript(change, sourceDialect);

    public Result<MyDataAdministrator.Application.Contracts.Admin.AdminScript> Build(MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest request) => OnAdminBuild(request);

    /// <summary>Every command the executor received.</summary>
    public List<DatabaseCommand> Commands { get; } = [];

    public Result<DatabaseCommand> BuildUpdate(DataEditTarget target, IReadOnlyList<EditValue> values, IReadOnlyList<object?> key) =>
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

    public ConnectorDescriptor Descriptor { get; }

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

    public IStreamingQueryExecutor StreamingExecutor => this;

    public ISqlLiteralFormatter LiteralFormatter => this;

    /// <summary>The last command asked to stream.</summary>
    public DatabaseCommand? LastStreamCommand { get; private set; }

    /// <summary>Columns the fake stream announces.</summary>
    public IReadOnlyList<ColumnDefinition> StreamColumns { get; set; } =
        [new ColumnDefinition("a", "int", typeof(int), false), new ColumnDefinition("b", "text", typeof(string), true)];

    /// <summary>Rows the fake stream delivers.</summary>
    public IReadOnlyList<object?[]> StreamRows { get; set; } = [[1, "x"], [2, "y"], [3, null]];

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
        await sink.BeginAsync(StreamColumns, cancellationToken);
        long rows = 0;
        foreach (var source in StreamRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = (object?[])source.Clone();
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

    public ITypeMapper TypeMapper => this;

    public Result<ConnectionTestInfo> TestResult { get; set; } =
        new ConnectionTestInfo("fake-server", "1.2.3", TimeSpan.FromMilliseconds(12));

    public ConnectionOptions? LastOptions { get; private set; }

    public string? SecretSeenDuringTest { get; private set; }

    public ExecuteHandler OnExecute { get; set; } = (_, _) =>
        Task.FromResult(Result<QueryExecutionResult>.Success(
            new QueryExecutionResult([], RowsAffected: 0, TimeSpan.Zero, null)));

    public DatabaseCommand? LastCommand { get; private set; }

    public IReadOnlyList<DatabaseObject> Objects { get; set; } = [];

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
        LastCommand = command;
        Commands.Add(command);
        return OnExecute(command, cancellationToken);
    }

    public Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session, MetadataQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<DatabaseObject>>.Success(Objects));

    public Task<Result<string>> GetCreateScriptAsync(
        IDatabaseSession session, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<string>.Success("CREATE TABLE t (id int);"));

    public CapabilityManifest GetManifest(ConnectionContext context) =>
        new(Descriptor.Id, Descriptor.Version, null, []);

    public string GetDisplayType(Type providerType, string? nativeType) => nativeType ?? providerType.Name;

    public bool TryConvertFromProvider(object? value, Type targetType, out object? converted)
    {
        converted = value;
        return true;
    }
}

internal sealed class FakeSession(SessionDescriptor descriptor) : IDatabaseSession
{
    public SessionDescriptor Descriptor { get; } = descriptor;

    public bool IsOpen { get; private set; } = true;

    public int Begins { get; private set; }

    public int Commits { get; private set; }

    public int Rollbacks { get; private set; }

    public Task<Result<Unit>> BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken)
    {
        Begins++;
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken)
    {
        Commits++;
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken)
    {
        Rollbacks++;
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

    public IDatabaseConnector GetRequired(ConnectorId id) => _items[id];
}

internal sealed class FakeSessionManager : ISessionManager
{
    public Dictionary<SessionId, SessionHandle> Handles { get; } = [];

    public List<ConnectionId> Opened { get; } = [];

    public SessionHandle Add(
        FakeConnector connector,
        bool readOnly = false,
        params CapabilityDescriptor[] capabilities) => AddFor(ConnectionId.New(), connector, readOnly, capabilities);

    /// <summary>Environment given to the sessions that are added next.</summary>
    public EnvironmentKind Environment { get; set; } = EnvironmentKind.Test;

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
        };
        Handles.Add(descriptor.SessionId, handle);
        return handle;
    }

    public Task<Result<SessionHandle>> OpenAsync(ConnectionId connectionId, CancellationToken cancellationToken)
    {
        Opened.Add(connectionId);
        var handle = Add(new FakeConnector());
        return Task.FromResult(Result<SessionHandle>.Success(handle));
    }

    public Task<Result<Unit>> CloseAsync(SessionId sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(Handles.Remove(sessionId)
            ? Result.Success()
            : Result.Failure(Error.NotFound("session.not_found", "Missing.")));

    public bool TryGet(SessionId sessionId, [NotNullWhen(true)] out SessionHandle? handle) =>
        Handles.TryGetValue(sessionId, out handle);

    public IReadOnlyCollection<SessionDescriptor> GetActiveSessions() =>
        Handles.Values.Select(h => h.Session.Descriptor).ToArray();
}

/// <summary>A planner that returns what the test set up and records what it was asked.</summary>
internal sealed class FakePlanner : MyDataAdministrator.Application.Abstractions.Schema.ISchemaPlanner
{
    public MyDataAdministrator.Application.Contracts.Schema.SchemaChangePlan Create { get; set; } = new([], []);

    public MyDataAdministrator.Application.Contracts.Schema.SchemaComparison Comparison { get; set; } = new([], new([], []));

    public (MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot Desired, MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot Current)? LastCompare { get; private set; }

    public MyDataAdministrator.Application.Contracts.Schema.SchemaChangePlan PlanCreate(MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot model) => Create;

    public MyDataAdministrator.Application.Contracts.Schema.SchemaComparison Compare(
        MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot desired, MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot current)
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
