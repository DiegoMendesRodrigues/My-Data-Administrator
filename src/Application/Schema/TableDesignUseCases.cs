using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Migration;

namespace MyDataAdministrator.Application.Schema;

/// <summary>
/// Creates a designed table with the rules of the synchronization (ADR-MDA-060): the request carries no script, the
/// confirmation is tied to the hash of the script generated again, a read-only connection blocks and audits, and the audit
/// trail and the history keep the hash and the counts, never the text.
/// </summary>
internal sealed class TableDesignUseCases(
    ISessionManager sessions,
    IStatementClassifier classifier,
    IStatementSplitter splitter,
    ISqlDialectRegistry dialects,
    IStatementRiskAnalyzer analyzer,
    IRiskEvaluator evaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    MigrationRecorder migrationRecorder,
    TimeProvider timeProvider,
    QueryExecutionLimits limits) : ITableDesignUseCases
{

    private static string OperationOf(CreateTableRequest request) => request.Design is AddToTableChange ? "admin.table.alter" : "admin.table.create";

    public Task<Result<string>> TemplateAsync(Guid sessionId, SqlTemplateKind kind, SchemaTable table, CancellationToken cancellationToken) =>
        Task.FromResult(sessions.TryGet(new SessionId(sessionId), out var handle)
            ? handle.Connector.AdminActions.BuildStatementTemplate(kind, table)
            : Result<string>.Failure(ApplicationErrors.SessionNotFound));

    public Task<Result<TableDesignerProfile?>> DescribeAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return Task.FromResult<Result<TableDesignerProfile?>>(ApplicationErrors.SessionNotFound);
        }

        var profile = handle.Capabilities.GetState(CapabilityKeys.AdminTableCreate).IsUsable() ? handle.Connector.AdminActions.DesignerProfile : null;
        return Task.FromResult(Result<TableDesignerProfile?>.Success(profile));
    }

    public Task<Result<SyncPreviewDto>> PreviewAsync(CreateTableRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var prepared = Prepare(request, out var handle);
        if (prepared.IsFailure)
        {
            return Task.FromResult<Result<SyncPreviewDto>>(prepared.Error!);
        }

        var sync = prepared.Value;
        var production = handle!.Context.Environment == EnvironmentKind.Production;
        var confirmation = sync.Blocked is null ? Ask(request, sync, production) : null;
        return Task.FromResult<Result<SyncPreviewDto>>(
            new SyncPreviewDto(sync.Plan, sync.Destructive, production, sync.Transactional, sync.Blocked, confirmation));
    }

    public async Task<Result<SyncResultDto>> ExecuteAsync(CreateTableRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var prepared = Prepare(request, out var handle);
        if (prepared.IsFailure)
        {
            return prepared.Error!;
        }

        var sync = prepared.Value;
        var statements = sync.Plan.Script.Statements;
        if (sync.Blocked == PreparedSync.ReadOnly)
        {
            await auditRecorder.RecordAsync(new AuditEntry(
                handle!.Context, Guid.NewGuid(), StatementIntent.SchemaChange, sync.Assessment, false, sync.Hash, statements.Count,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, OperationOf(request)));
            return ApplicationErrors.ReadOnlyViolation;
        }

        if (sync.Blocked is not null || statements.Count == 0)
        {
            var reason = string.Join(' ', sync.Plan.Script.Notes.Where(n => n.Blocking).Select(n => n.Message));
            return Error.Validation(PreparedSync.Incompatible, reason.Length > 0 ? reason : "This database cannot run the script; nothing was run.");
        }

        if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.SessionId, sync.Hash))
        {
            var prompt = Ask(request, sync, handle!.Context.Environment == EnvironmentKind.Production);
            return new SyncResultDto(SyncStatus.ConfirmationRequired, statements.Count, 0, ApplicationErrors.ConfirmationRequired.Code, ApplicationErrors.ConfirmationRequired.Message, null, prompt);
        }

        if (!handle!.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        var started = timeProvider.GetUtcNow();
        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            var (status, applied, errorCode, message, failedStep) = await SchemaScriptRunner.RunAsync(
                handle, statements, sync.Transactional, limits.MaxCommandTimeoutSeconds, linked.Token);
            var cancelled = status == MigrationStatus.Cancelled;
            await migrationRecorder.RecordAsync(new MigrationRun(
                Guid.NewGuid(), handle.Context.ConnectionId, started, status, statements.Count, applied, sync.Destructive, sync.Hash, errorCode));
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.SchemaChange, sync.Assessment, true, sync.Hash, statements.Count,
                status == MigrationStatus.Applied ? AuditOutcome.Succeeded : cancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, errorCode, OperationOf(request)));

            if (cancelled)
            {
                return Result<SyncResultDto>.Cancelled();
            }

            var outcome = status switch
            {
                MigrationStatus.Applied => SyncStatus.Applied,
                MigrationStatus.RolledBack => SyncStatus.RolledBack,
                MigrationStatus.PartiallyApplied => SyncStatus.PartiallyApplied,
                _ => SyncStatus.Failed,
            };
            return new SyncResultDto(outcome, statements.Count, applied, errorCode, message, failedStep, null);
        }
    }

    private Result<PreparedSync> Prepare(CreateTableRequest request, out SessionHandle? handle)
    {
        if (!sessions.TryGet(new SessionId(request.SessionId), out handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!handle.Capabilities.GetState(CapabilityKeys.AdminTableCreate).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.AdminTableCreate);
        }

        if (request.Design is not (DesignTableChange or AddToTableChange or CopyTableChange))
        {
            return Error.Validation("ddl.change_unsupported", "This change of structure cannot be made here.");
        }

        var dialect = dialects.Resolve(handle.Context.ConnectorId.Value).Id;
        var script = handle.Connector.AdminActions.BuildSchemaScript(request.Design, dialect);
        return script.IsFailure
            ? script.Error!
            : SyncSupport.Gate(handle, script.Value, [], classifier, splitter, dialects, analyzer, evaluator);
    }

    private ConfirmationRequestDto Ask(CreateTableRequest request, PreparedSync sync, bool production)
    {
        var ticket = confirmationTokens.Issue(request.SessionId, sync.Hash);
        return new ConfirmationRequestDto(
            ticket.Token, sync.Assessment.Target ?? string.Empty, StatementIntent.SchemaChange.ToString(), sync.Destructive, production, ticket.ExpiresAtUtc);
    }
}
