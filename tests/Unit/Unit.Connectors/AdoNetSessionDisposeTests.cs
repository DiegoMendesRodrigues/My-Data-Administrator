using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>Closing a session interrupts its command, even when the server reports success (MySQL SLEEP).</summary>
public sealed class AdoNetSessionDisposeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ACommandInterruptedByDisposingIsNotASuccessEvenIfTheServerSaysSo()
    {
        var provider = new FakeProvider();
        var session = new AdoNetSession(
            new OpenConnection(),
            new SessionDescriptor(SessionId.New(), ConnectionId.New(), new ConnectorId("fake"), "fake", "1", DateTimeOffset.UnixEpoch, SessionState.Open),
            provider,
            readOnly: false);
        var executor = new SleepingExecutor(provider);

        var running = executor.ExecuteAsync(session, new DatabaseCommand("SELECT SLEEP(30)", new Dictionary<string, object?>(), null, false), null, Ct);
        await executor.Started.Task.WaitAsync(Ct);
        await session.DisposeAsync();
        var result = await running;

        Assert.True(result.IsFailure);
        Assert.Equal(provider.SessionClosed, result.Error);
    }

    private sealed class SleepingExecutor(AdoNetProvider provider) : AdoNetQueryExecutor(provider)
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<Result<QueryExecutionResult>> ExecuteCoreAsync(
            AdoNetSession session, DbConnection connection, DbTransaction? transaction, DatabaseCommand command, CancellationToken cancellationToken)
        {
            Started.SetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken).ContinueWith(static _ => { }, TaskScheduler.Default);
            return new QueryExecutionResult([], null, TimeSpan.Zero, null);
        }
    }

    private sealed class FakeProvider() : AdoNetProvider("fake", "Fake")
    {
        public override Error MapException(DbException exception) => Error.Cancelled;
    }

    private sealed class OpenConnection : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;

        public override string Database => string.Empty;

        public override string DataSource => string.Empty;

        public override string ServerVersion => "1";

        public override ConnectionState State => ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();

        public override void Close()
        {
        }

        public override void Open()
        {
        }

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => throw new NotSupportedException();
    }
}
