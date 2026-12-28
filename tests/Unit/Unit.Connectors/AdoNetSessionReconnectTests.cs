using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>A dropped connection is opened again before the next operation, and nothing runs twice (ADR-MDA-056).</summary>
public sealed class AdoNetSessionReconnectTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeProvider _provider = new();
    private readonly FakeFactory _factory;
    private int _secretsRead;

    public AdoNetSessionReconnectTests() => _factory = new FakeFactory(new ManualClock(), _provider);

    [Fact]
    public async Task ADroppedConnectionIsOpenedAgainAndTheWorkRunsOnce()
    {
        await using var session = await OpenAsync();
        _factory.Last.Drop();

        Assert.True(session.IsOpen);
        var executor = new CountingExecutor(_provider);
        var result = await RunAsync(executor, session);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, executor.Runs);
        Assert.Equal(2, _factory.Connections.Count);
        Assert.Equal(1, _secretsRead);
        Assert.True(((IReconnectableSession)session).ConsumeReconnected());
        Assert.False(((IReconnectableSession)session).ConsumeReconnected());
    }

    [Fact]
    public async Task AnIdleConnectionThatNoLongerAnswersIsReplaced()
    {
        await using var session = await OpenAsync();
        _factory.Last.Silent = true;
        _factory.Clock.Advance(TimeSpan.FromMinutes(2));

        var result = await RunAsync(new CountingExecutor(_provider), session);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, _factory.Connections.Count);
    }

    // Hosted MySQL servers close idle connections after a few seconds, without the driver noticing.
    [Fact]
    public async Task AConnectionIdleForTenSecondsIsCheckedBeforeItIsUsed()
    {
        await using var session = await OpenAsync();
        _factory.Last.Silent = true;
        _factory.Clock.Advance(TimeSpan.FromSeconds(10));

        var result = await RunAsync(new CountingExecutor(_provider), session);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, _factory.Connections.Count);
    }

    [Fact]
    public async Task ADropWithATransactionOpenIsReportedAndTheWorkDoesNotRun()
    {
        await using var session = await OpenAsync();
        Assert.True((await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct)).IsSuccess);
        _factory.Last.Drop();
        var executor = new CountingExecutor(_provider);

        var lost = await RunAsync(executor, session);
        var next = await RunAsync(executor, session);

        Assert.Equal(_provider.ConnectionLostInTransaction, lost.Error);
        Assert.True(next.IsSuccess);
        Assert.Equal(1, executor.Runs);
    }

    // The connection breaks while the statement runs: the loss of the transaction is what the user must be told.
    [Fact]
    public async Task ADropWhileAStatementRunsInATransaction_IsTheLossOfTheTransaction()
    {
        await using var session = await OpenAsync();
        Assert.True((await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct)).IsSuccess);
        var executor = new CountingExecutor(_provider) { Failure = _provider.Unreachable("dropped"), OnRun = () => _factory.Last.Drop() };

        var lost = await RunAsync(executor, session);

        Assert.Equal(_provider.ConnectionLostInTransaction, lost.Error);
        Assert.False(((AdoNetSession)session).InTransaction);
    }

    // BEGIN typed in the editor: the driver knows of no transaction, and the work pending in it is gone with the connection.
    [Fact]
    public async Task ADropAfterATypedBeginIsReportedAndNothingRunsOnANewConnectionByItself()
    {
        await using var session = await OpenAsync();
        var executor = new CountingExecutor(_provider);
        Assert.True((await RunAsync(executor, session, TransactionEffect.Begins)).IsSuccess);
        _factory.Last.Drop();

        var lost = await RunAsync(executor, session);
        var next = await RunAsync(executor, session);

        Assert.Equal(_provider.ConnectionLostInTransaction, lost.Error);
        Assert.True(next.IsSuccess);
        Assert.Equal(2, executor.Runs);
        Assert.Equal(2, _factory.Connections.Count);
    }

    [Theory]
    [InlineData(TransactionEffect.Begins, TransactionEffect.Ends, true)]
    [InlineData(TransactionEffect.ManualCommitOn, TransactionEffect.Ends, false)]
    [InlineData(TransactionEffect.ManualCommitOn, TransactionEffect.ManualCommitOff, true)]
    public async Task OnlyAFinishedTypedTransactionReconnectsInSilence(TransactionEffect first, TransactionEffect then, bool silent)
    {
        await using var session = await OpenAsync();
        var executor = new CountingExecutor(_provider);
        await RunAsync(executor, session, first);
        await RunAsync(executor, session, then);
        _factory.Last.Drop();

        Assert.Equal(silent, (await RunAsync(executor, session)).IsSuccess);
    }

    // A COMMIT that fails did not end anything.
    [Fact]
    public async Task AFailedEndLeavesTheTransactionOpen()
    {
        await using var session = await OpenAsync();
        var executor = new CountingExecutor(_provider);
        await RunAsync(executor, session, TransactionEffect.Begins);
        executor.Failure = _provider.Unreachable("refused");
        executor.Category = ErrorCategory.Validation;
        await RunAsync(executor, session, TransactionEffect.Ends);
        executor.Failure = null;
        _factory.Last.Drop();

        Assert.Equal(_provider.ConnectionLostInTransaction, (await RunAsync(executor, session)).Error);
    }

    [Fact]
    public async Task ANetworkFailureInATypedTransaction_IsTheLossOfTheTransaction_AndTheConnectionIsReplaced()
    {
        await using var session = await OpenAsync();
        var executor = new CountingExecutor(_provider);
        await RunAsync(executor, session, TransactionEffect.Begins);
        _factory.Last.Silent = true; // Still "open" for the driver.
        executor.Failure = _provider.Unreachable("dropped");

        var failed = await RunAsync(executor, session);
        executor.Failure = null;
        var next = await RunAsync(executor, session);

        Assert.Equal(_provider.ConnectionLostInTransaction, failed.Error);
        Assert.True(next.IsSuccess);
        Assert.Equal(2, _factory.Connections.Count);
    }

    // An edit, an import or a transfer would commit what the user left pending.
    [Fact]
    public async Task NoOtherTransactionStartsOverATypedOne()
    {
        await using var session = await OpenAsync();
        await RunAsync(new CountingExecutor(_provider), session, TransactionEffect.Begins);

        var begun = await session.BeginTransactionAsync(new TransactionOptions(null, false), Ct);

        Assert.Equal(_provider.TransactionOpen, begun.Error);
    }

    [Fact]
    public async Task AFailedReconnectReturnsItsErrorAndTheNextOperationTriesAgain()
    {
        await using var session = await OpenAsync();
        _factory.Last.Drop();
        _factory.Failure = _provider.Unreachable("offline");
        var executor = new CountingExecutor(_provider);

        var offline = await RunAsync(executor, session);
        _factory.Failure = null;
        var online = await RunAsync(executor, session);

        Assert.Equal("fake.unreachable", offline.Error!.Code);
        Assert.True(online.IsSuccess);
        Assert.Equal(1, executor.Runs);
    }

    private async Task<IDatabaseSession> OpenAsync()
    {
        var options = new ConnectionOptions("fake", null, null, null, false, false, TimeSpan.FromSeconds(5), new Dictionary<string, string>());
        var session = (await _factory.OpenAsync(options, Ct)).Value!;
        ((IReconnectableSession)session).AttachReconnection((use, _) =>
        {
            _secretsRead++;
            return use(options);
        });
        return session;
    }

    private static Task<Result<QueryExecutionResult>> RunAsync(
        CountingExecutor executor, IDatabaseSession session, TransactionEffect effect = TransactionEffect.None) =>
        executor.ExecuteAsync(
            session, new DatabaseCommand("SELECT 1", new Dictionary<string, object?>(), null, false) { TransactionEffect = effect }, null, Ct);

    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan by) => _ticks += by.Ticks;
    }

    private sealed class FakeFactory(ManualClock clock, AdoNetProvider provider) : AdoNetConnectionFactory("fake", clock)
    {
        public ManualClock Clock { get; } = clock;

        public List<FakeConnection> Connections { get; } = [];

        public FakeConnection Last => Connections[^1];

        public Error? Failure { get; set; }

        protected override Task<Result<OpenedConnection>> OpenConnectionAsync(ConnectionOptions options, CancellationToken cancellationToken)
        {
            if (Failure is { } failure)
            {
                return Task.FromResult<Result<OpenedConnection>>(failure);
            }

            var connection = new FakeConnection();
            Connections.Add(connection);
            return Task.FromResult<Result<OpenedConnection>>(new OpenedConnection(connection, "fake", "1"));
        }

        protected override IDatabaseSession CreateSession(DbConnection connection, SessionDescriptor descriptor, ConnectionOptions options) =>
            new AdoNetSession(connection, descriptor, provider, readOnly: false);
    }

    private sealed class CountingExecutor(AdoNetProvider provider) : AdoNetQueryExecutor(provider)
    {
        public int Runs { get; private set; }

        public Error? Failure { get; set; }

        public ErrorCategory Category { get; set; } = ErrorCategory.Network;

        public Action? OnRun { get; set; }

        protected override Task<Result<QueryExecutionResult>> ExecuteCoreAsync(
            AdoNetSession session, DbConnection connection, DbTransaction? transaction, DatabaseCommand command, CancellationToken cancellationToken)
        {
            OnRun?.Invoke();
            Runs++;
            return Task.FromResult<Result<QueryExecutionResult>>(Failure is { } failure
                ? new Error(failure.Code, failure.Message, Category)
                : new QueryExecutionResult([], null, TimeSpan.Zero, null));
        }
    }

    private sealed class FakeProvider() : AdoNetProvider("fake", "Fake")
    {
        public override Error MapException(DbException exception) => Error.Cancelled;
    }

    private sealed class FakeConnection : DbConnection
    {
        private ConnectionState _state = ConnectionState.Open;

        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;

        public override string Database => string.Empty;

        public override string DataSource => string.Empty;

        public override string ServerVersion => "1";

        public override ConnectionState State => _state;

        // The server is gone but the driver does not know yet: the ping fails.
        public bool Silent { get; set; }

        public void Drop() => _state = ConnectionState.Closed;

        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();

        public override void Close() => Drop();

        public override void Open()
        {
        }

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => new FakeTransaction(this);

        protected override DbCommand CreateDbCommand() => throw new InvalidOperationException(Silent ? "gone" : "unused");
    }

    private sealed class FakeTransaction(DbConnection connection) : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;

        protected override DbConnection DbConnection => connection;

        public override void Commit()
        {
        }

        public override void Rollback()
        {
        }
    }

    [Fact]
    public async Task AfterANetworkFailure_TheConnectionIsCheckedEvenWhenItWasJustUsed()
    {
        await using var session = (AdoNetSession)await OpenAsync();
        _factory.Last.Silent = true; // Still "open" for the driver.

        var failed = await session.RunAsync<int>((_, _, _) => Task.FromResult<Result<int>>(_provider.Unreachable("dropped")), Ct);
        Assert.Single(_factory.Connections);
        var thrown = await session.RunAsync<int>((_, _, _) => throw new IOException("dropped"), Ct);
        var next = await session.RunAsync<int>((_, _, _) => Task.FromResult<Result<int>>(1), Ct);

        Assert.True(failed.IsFailure);
        Assert.True(thrown.IsFailure);
        Assert.True(next.IsSuccess);
        Assert.Equal(2, _factory.Connections.Count);
    }

    // MySqlProtocolException and others report a broken connection as an InvalidOperationException.
    [Fact]
    public async Task ABrokenConnection_IsNotReportedAsAClosedSession_AndTheNextOperationReconnects()
    {
        await using var session = (AdoNetSession)await OpenAsync();
        var runs = 0;

        var broken = await session.RunAsync<int>(
            (connection, _, _) =>
            {
                runs++;
                connection.Close();
                throw new InvalidOperationException("Packet received out-of-order.");
            },
            Ct);
        var next = await session.RunAsync<int>((_, _, _) => Task.FromResult<Result<int>>(1), Ct);

        Assert.Equal(("fake.connection_lost", ErrorCategory.Network), (broken.Error!.Code, broken.Error.Category));
        Assert.Contains("out-of-order", broken.Error.Message, StringComparison.Ordinal);
        Assert.Equal(1, runs);
        Assert.True(next.IsSuccess);
        Assert.Equal(2, _factory.Connections.Count);
    }
}
