using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.Application.DataTransfer;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.Application.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The batch transfer: analysis first, one confirmation, one transaction per unit, dependents of a failure left out (ADR-MDA-073).</summary>
public sealed class BatchTransferTests
{
    private static readonly CapabilityDescriptor[] All =
    [
        new(CapabilityKeys.DataTransfer, CapabilityState.Complete),
        new(CapabilityKeys.SchemaRead, CapabilityState.Complete),
        new(CapabilityKeys.Transactions, CapabilityState.Complete),
        new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Complete),
    ];

    private readonly FakeConnector _source = new("src");
    private readonly FakeConnector _target = new("dst");
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IServiceProvider _security;
    private readonly Planner _planner = new();
    private readonly Leftovers _leftovers = new();
    private Tables? _tables;

    public BatchTransferTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _source.Objects = [Column("a")];
        _target.Objects = [Column("a")];
        _source.Schema = new("fake", "1", "db", [Table("parent"), Table("child"), Table("free")], []);
        _target.Schema = new("sqlite", "1", "db", [], []);
        _source.OnExecute = (_, _) => Count(2);
        _target.OnExecute = (command, _) => Done(command);
        _target.InsertBatchRows = 10;
        _source.StreamColumns = [new ColumnDefinition("a", "integer", typeof(long), false)];
        _source.StreamRows = [[1], [2]];
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<Result<QueryExecutionResult>> Count(long count) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult(
        [new QueryResultSet([new ColumnDefinition("n", "bigint", typeof(long), false)], Rows(count))], null, TimeSpan.Zero, null)));

    private static Task<Result<QueryExecutionResult>> Done(DatabaseCommand command) =>
        Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], command.Text.Split(';').Length, TimeSpan.Zero, null)));

    private static async IAsyncEnumerable<IReadOnlyList<object?>> Rows(long count)
    {
        yield return [count];
        await Task.CompletedTask;
    }

    private static DatabaseObject Column(string name) =>
        new($"column/main/t/{name}", name, DatabaseObjectKind.Column, "table/main/t", null, "INTEGER", null, true, "INTEGER", new Dictionary<string, string?>());

    private static SchemaTable Table(string name) =>
        new(null, name, [new SchemaColumn("a", "integer", null, null, null, null, false, null, false)], null, [], [], [], []);

    // The parent first, the child after it, a free table last; each one in its own unit.
    private sealed class Planner : IBatchTransferPlanner
    {
        /// <summary>A cycle of an empty table that exists and a new one, whose key to it is written after the rows.</summary>
        public bool ExistingInACycle { get; set; }

        public Task<BatchPlan> PlanAsync(BatchPlanInput input, Func<SchemaProbe, CancellationToken, Task<long?>> probe, CancellationToken cancellationToken)
        {
            static BatchPlannedTable Planned(SchemaTable table, params string[] dependsOn) => new(
                table, table, BatchTableAction.Create, ["a"], new CreateTableChange(table, new HashSet<SchemaForeignKey>()), [], [], dependsOn, null, null);

            var tables = input.Source.Tables;
            if (ExistingInACycle)
            {
                var key = new SchemaForeignKey("fk", ["a"], null, "parent", ["a"], "NO ACTION", "NO ACTION");
                return Task.FromResult(new BatchPlan(
                    [[Planned(tables[0]) with { Action = BatchTableAction.UseExisting, Create = null }, Planned(tables[1]) with { ForeignKeys = [new AddForeignKeyChange(tables[1], key)] }]], [], []));
            }

            return Task.FromResult(new BatchPlan([[Planned(tables[0])], [Planned(tables[1], "parent")], [Planned(tables[2])]], [], []));
        }
    }

    private sealed class Leftovers : ITransferUnitRepository
    {
        public List<TransferUnit> Added { get; } = [];

        public List<Guid> Removed { get; } = [];

        public Task<Result<Unit>> AddAsync(TransferUnit unit, CancellationToken cancellationToken)
        {
            Added.Add(unit);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken)
        {
            Removed.Add(id);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<IReadOnlyList<TransferUnit>>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Result<IReadOnlyList<TransferUnit>>.Success(Added.Where(u => !Removed.Contains(u.Id)).ToList()));
    }

    // The target lists what was created so far.
    private sealed class Tables(FakeConnector target, Func<Guid, bool> isTarget) : IListTablesUseCase
    {
        public List<string> Existing { get; } = [];

        public Task<Result<IReadOnlyList<TableRefDto>>> ExecuteAsync(Guid sessionId, CancellationToken cancellationToken)
        {
            var names = isTarget(sessionId)
                ? Existing.Concat(target.Commands.Where(c => c.Text.StartsWith("CREATE TABLE ", StringComparison.Ordinal)).Select(c => c.Text[13..])).Distinct()
                : ["parent", "child", "free"];
            return Task.FromResult(Result<IReadOnlyList<TableRefDto>>.Success([.. names.Select(n => new TableRefDto("table/main/" + n, "main", n))]));
        }
    }

    private (BatchTransferRequest Request, FakeSession Target, BatchTransferUseCase UseCase) Open(bool readOnly = false, CapabilityDescriptor[]? capabilities = null)
    {
        var source = _sessions.Add(_source, false, All);
        var target = _sessions.Add(_target, readOnly, capabilities ?? All);
        var targetId = target.Session.Descriptor.SessionId.Value;
        _tables = new Tables(_target, id => id == targetId);
        var useCase = new BatchTransferUseCase(
            _sessions, _tables, _planner, SqlEngine.Classifier, SqlEngine.Splitter, SqlEngine.Dialects,
            _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
            new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
            new MigrationRecorder(new InMemoryMigrationHistory(), _time, NullLogger<MigrationRecorder>.Instance),
            new QueryExecutionLimits(), _leftovers, _time, NullLogger<BatchTransferUseCase>.Instance);
        var request = new BatchTransferRequest(source.Session.Descriptor.SessionId.Value, targetId, [new BatchTableChoice(null, "child")]);
        return (request, (FakeSession)target.Session, useCase);
    }

    [Fact]
    public async Task FirstCall_OnlyAnalyses_AndTheTokenThenRunsOneTransactionPerUnit()
    {
        var (request, target, useCase) = Open();

        var asked = (await useCase.ExecuteAsync(request, null, Ct)).Value;

        Assert.NotNull(asked.Confirmation);
        Assert.Equal(3, asked.Tables.Count);
        Assert.Equal(0, target.Begins);
        Assert.Empty(_target.Commands);

        var done = (await useCase.ExecuteAsync(request with { ConfirmationToken = asked.Confirmation.Token }, null, Ct)).Value;

        Assert.True(done.Applied, done.Units.FirstOrDefault(u => u.ErrorCode is not null)?.Message);
        Assert.Equal(6, done.Units.Sum(u => u.RowsCopied));
        Assert.Equal((3, 3, 0), (target.Begins, target.Commits, target.Rollbacks));
        Assert.Equal(3, _audit.Items.Count(a => a.Operation == "data.transfer"));
    }

    [Fact]
    public async Task AFailedUnit_IsUndone_WhatDependsOnItDoesNotStart_AndTheOthersRun()
    {
        var (request, target, useCase) = Open();
        _target.OnExecute = (command, _) => command.Text == "CREATE TABLE parent"
            ? Task.FromResult(Result<QueryExecutionResult>.Failure(Error.Conflict("db.refused", "refused")))
            : Done(command);
        var token = (await useCase.ExecuteAsync(request, null, Ct)).Value.Confirmation!.Token;

        var done = (await useCase.ExecuteAsync(request with { ConfirmationToken = token }, null, Ct)).Value;

        Assert.False(done.Applied);
        Assert.Equal([BatchUnitStatus.Failed, BatchUnitStatus.NotStarted, BatchUnitStatus.Completed], done.Units.Select(u => u.Status));
        Assert.Equal("parent", done.Units[1].DependsOn);
        Assert.Equal((2, 1, 1), (target.Begins, target.Commits, target.Rollbacks));
    }

    [Fact]
    public async Task ACommitThatMayHaveHappened_IsUnknown_AndNothingElseRuns()
    {
        var (request, target, useCase) = Open();
        var token = (await useCase.ExecuteAsync(request, null, Ct)).Value.Confirmation!.Token;
        target.FailCommitWith = new Error("db.connection_lost", "lost", ErrorCategory.Network);

        var done = (await useCase.ExecuteAsync(request with { ConfirmationToken = token }, null, Ct)).Value;

        Assert.Equal([BatchUnitStatus.Unknown, BatchUnitStatus.NotStarted, BatchUnitStatus.NotStarted], done.Units.Select(u => u.Status));
        Assert.Equal(1, target.Begins);
    }

    [Fact]
    public async Task AChangedAnalysis_AsksAgain()
    {
        var (request, target, useCase) = Open();
        var token = (await useCase.ExecuteAsync(request, null, Ct)).Value.Confirmation!.Token;
        _source.OnExecute = (_, _) => Count(3);

        var again = (await useCase.ExecuteAsync(request with { ConfirmationToken = token }, null, Ct)).Value;

        Assert.NotNull(again.Confirmation);
        Assert.Equal(0, target.Begins);
    }

    [Fact]
    public async Task AReadOnlyTarget_IsBlockedAndAudited()
    {
        var (request, target, useCase) = Open(readOnly: true);

        var result = await useCase.ExecuteAsync(request, null, Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(AuditOutcome.Blocked, Assert.Single(_audit.Items).Outcome);
        Assert.Equal(0, target.Begins);
    }

    [Fact]
    public async Task ATargetWithoutTransactionalDdl_IsNotSupported()
    {
        var (request, _, useCase) = Open(capabilities: [.. All.Where(c => c.Key != CapabilityKeys.SchemaTransactionalDdl)]);

        var result = await useCase.ExecuteAsync(request, null, Ct);

        Assert.True(result.IsFailure);
        Assert.Empty(_target.Commands);
    }

    [Fact]
    public async Task ADialectWithoutTheTransactionalPath_IsNotSupported()
    {
        var (request, _, useCase) = Open();
        _target.Schema = _target.Schema with { Dialect = "db2" };

        var result = await useCase.ExecuteAsync(request, null, Ct);

        Assert.True(result.IsFailure);
        Assert.Empty(_target.Commands);
    }

    // MySQL commits each DDL: the fake behaves like it, listing only what was created and not dropped.
    private (BatchTransferRequest Request, FakeSession Target, BatchTransferUseCase UseCase) OpenMySql(Func<DatabaseCommand, bool> refuses)
    {
        var (request, target, useCase) = Open(capabilities: [.. All.Where(c => c.Key != CapabilityKeys.SchemaTransactionalDdl)]);
        _target.Schema = _target.Schema with { Dialect = "mysql" };
        _target.OnExecute = (command, _) =>
        {
            if (refuses(command))
            {
                return Task.FromResult(Result<QueryExecutionResult>.Failure(Error.Conflict("db.refused", "refused")));
            }

            if (command.Text.StartsWith("CREATE TABLE ", StringComparison.Ordinal))
            {
                var name = command.Text[13..];
                _target.Schema = _target.Schema with { Tables = [.. _target.Schema.Tables, Table(name)] };
            }

            if (command.Text.StartsWith("DROP TABLE ", StringComparison.Ordinal))
            {
                _target.Schema = _target.Schema with { Tables = [.. _target.Schema.Tables.Where(t => t.Name != command.Text[11..])] };
            }

            // The rows of a table that is about to be dropped: none, the insert was rolled back.
            return command.Text.StartsWith("SELECT COUNT", StringComparison.Ordinal) ? Count(0) : Done(command);
        };
        _target.OnSchemaScript = (change, _) => new SchemaScript(
            [change is DropTableChange drop ? new SchemaScriptStatement("DROP TABLE " + drop.Table.Name, drop.Table.Name, true)
                : change is AddForeignKeyChange key ? new SchemaScriptStatement("ALTER TABLE " + key.Table.Name + " ADD KEY", key.Table.Name, false)
                : new SchemaScriptStatement("CREATE TABLE " + ((CreateTableChange)change).Table.Name, ((CreateTableChange)change).Table.Name, false)],
            []);
        return (request, target, useCase);
    }

    [Fact]
    public async Task WithoutTransactionalDdl_AFailedUnit_DropsOnlyWhatItCreated()
    {
        var (request, target, useCase) = OpenMySql(_target_Fails);
        var asked = (await useCase.ExecuteAsync(request, null, Ct)).Value;

        Assert.Equal(["parent", "child", "free"], asked.DroppedOnFailure);
        Assert.True(asked.Confirmation is not null);

        _failInsert = true;
        var done = (await useCase.ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.Equal([BatchUnitStatus.Failed, BatchUnitStatus.NotStarted, BatchUnitStatus.Failed], done.Units.Select(u => u.Status));
        Assert.Equal(["DROP TABLE parent", "DROP TABLE free"], _target.Commands.Select(c => c.Text).Where(t => t.StartsWith("DROP", StringComparison.Ordinal)));
        Assert.Empty(_target.Schema.Tables);
        Assert.Equal(2, _audit.Items.Count(a => a.Operation == "data.transfer.undo"));
        Assert.Equal(2, _leftovers.Added.Count);
        Assert.Equal(2, _leftovers.Removed.Count);
        Assert.Equal(2, target.Rollbacks);
    }

    [Fact]
    public async Task WithoutTransactionalDdl_ADropThatFails_LeavesTheUnitRecorded()
    {
        var (request, _, useCase) = OpenMySql(c => _target_Fails(c) || c.Text.StartsWith("DROP", StringComparison.Ordinal));
        var asked = (await useCase.ExecuteAsync(request, null, Ct)).Value;

        _failInsert = true;
        var done = (await useCase.ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.Equal(BatchUnitStatus.Incomplete, done.Units[0].Status);
        Assert.Contains("parent", done.Units[0].Message, StringComparison.Ordinal);
        Assert.Empty(_leftovers.Removed);
    }

    [Fact]
    public async Task WithoutTransactionalDdl_AnUnansweredCreate_IsNeverDropped()
    {
        var (request, _, useCase) = OpenMySql(_ => false);
        var asked = (await useCase.ExecuteAsync(request, null, Ct)).Value;
        _target.OnExecute = (command, _) => command.Text.StartsWith("CREATE", StringComparison.Ordinal)
            ? Task.FromResult(Result<QueryExecutionResult>.Failure(new Error("db.connection_lost", "lost", ErrorCategory.Network)))
            : Done(command);

        var done = (await useCase.ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.Equal(BatchUnitStatus.Unknown, done.Units[0].Status);
        Assert.DoesNotContain(_target.Commands, c => c.Text.StartsWith("DROP", StringComparison.Ordinal));
        Assert.Empty(_leftovers.Removed);
    }

    // The rows of the empty table that was there are committed before the key that fails: they stay, and it has to be said. Taken for
    // an undone unit, they would be copied a second time.
    [Fact]
    public async Task WithoutTransactionalDdl_RowsCommittedInAnExistingTable_AreReported_WhenALateKeyFails()
    {
        _planner.ExistingInACycle = true;
        var (request, target, useCase) = OpenMySql(c => c.Text.StartsWith("ALTER", StringComparison.Ordinal));
        _target.Schema = _target.Schema with { Tables = [Table("parent")] };
        _tables!.Existing.Add("parent");
        var asked = (await useCase.ExecuteAsync(request, null, Ct)).Value;

        var done = (await useCase.ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        var unit = Assert.Single(done.Units);
        Assert.Equal((BatchUnitStatus.Incomplete, "db.refused"), (unit.Status, unit.ErrorCode));
        Assert.Contains("parent (it keeps the 2 rows copied)", unit.Message, StringComparison.Ordinal);
        Assert.Equal(1, target.Commits);
        Assert.Equal(["DROP TABLE child"], _target.Commands.Select(c => c.Text).Where(t => t.StartsWith("DROP", StringComparison.Ordinal)));
        Assert.Equal(["parent", "child"], Assert.Single(_leftovers.Added).Tables);
        Assert.Empty(_leftovers.Removed);
    }

    // Somebody else wrote in the new table in the meantime: dropping it would lose what is not ours.
    [Fact]
    public async Task WithoutTransactionalDdl_ANewTableWithRowsOfOthers_IsNotDropped()
    {
        var (request, _, useCase) = OpenMySql(_target_Fails);
        var asked = (await useCase.ExecuteAsync(request, null, Ct)).Value;
        var inner = _target.OnExecute!;
        _target.OnExecute = (command, token) => command.Text.StartsWith("SELECT COUNT", StringComparison.Ordinal) ? Count(5) : inner(command, token);

        _failInsert = true;
        var done = (await useCase.ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.Equal(BatchUnitStatus.Incomplete, done.Units[0].Status);
        Assert.Contains("it holds 5 rows", done.Units[0].Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_target.Commands, c => c.Text.StartsWith("DROP", StringComparison.Ordinal));
        Assert.Empty(_leftovers.Removed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelledWhileARowIsWritten_UndoesTheUnit_AndStartsNoOther(bool transactionalDdl)
    {
        using var cancel = new CancellationTokenSource();
        var (request, target, useCase) = transactionalDdl ? Open() : OpenMySql(_ => false);
        var inner = _target.OnExecute!;
        _target.OnExecute = (command, token) =>
        {
            if (command.Text.StartsWith("insert", StringComparison.OrdinalIgnoreCase))
            {
                cancel.Cancel();
                throw new OperationCanceledException(cancel.Token);
            }

            return inner(command, token);
        };
        var asked = (await useCase.ExecuteAsync(request, null, Ct)).Value;

        var done = (await useCase.ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, cancel.Token)).Value;

        Assert.Equal([BatchUnitStatus.Failed, BatchUnitStatus.NotStarted, BatchUnitStatus.NotStarted], done.Units.Select(u => u.Status));
        Assert.Equal((1, 0, 1), (target.Begins, target.Commits, target.Rollbacks));
        Assert.Equal(AuditOutcome.Cancelled, _audit.Items.First(a => a.Operation == "data.transfer").Outcome);
        Assert.Equal(!transactionalDdl, _target.Commands.Any(c => c.Text == "DROP TABLE parent"));
        Assert.Equal(_leftovers.Added.Count, _leftovers.Removed.Count);
    }

    [Fact]
    public async Task BadRequests_AreRefusedBeforeAnythingIsRead()
    {
        var (request, _, useCase) = Open();

        var none = await useCase.ExecuteAsync(request with { Tables = [] }, null, Ct);
        var same = await useCase.ExecuteAsync(request with { TargetSessionId = request.SourceSessionId }, null, Ct);
        var closed = await useCase.ExecuteAsync(request with { TargetSessionId = Guid.NewGuid() }, null, Ct);

        Assert.Equal(["transfer.request_invalid", "transfer.same_session", "session.not_found"], new[] { none, same, closed }.Select(r => r.Error!.Code));
        Assert.Empty(_source.Commands);
    }

    // MySQL lists every database of the server: another one with a table of the same name must not hide the new one.
    [Theory]
    [InlineData("shop", "table/shop/t07")]
    [InlineData("backup", "table/backup/t07")]
    [InlineData(null, null)]
    public void ATableWithTheSameNameInAnotherDatabase_IsNotTaken(string? database, string? expected)
    {
        var table = Table("t07");
        var planned = new BatchPlannedTable(table, table, BatchTableAction.Create, ["a"], null, [], [], [], null, null);
        TableRefDto[] refs = [new("table/backup/t07", "backup", "t07"), new("table/shop/t07", "shop", "t07")];

        Assert.Equal(expected, BatchTransferUseCase.TargetId(planned, refs, database));
    }

    private bool _failInsert;

    private bool _target_Fails(DatabaseCommand command) => _failInsert && command.Text.StartsWith("insert", StringComparison.OrdinalIgnoreCase);

    [Theory]
    [InlineData("sales", "sales", true)]
    [InlineData("sales", "SALES", true)]
    [InlineData("sales", "stock", false)]
    [InlineData(null, "stock", true)]
    public void TwoSessionsOfOneConnection_AreTheSameDatabase_UnlessBothNameDifferentOnes(string? source, string? target, bool same)
    {
        var connection = ConnectionId.New();
        ConnectionContext Context(string? database) => new(connection, new ConnectorId("src"), EnvironmentKind.Test, false, database);

        Assert.Equal(same, TableCopy.SameDatabase(Context(source), Context(target)));
    }
}
