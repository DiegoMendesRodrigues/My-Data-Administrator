using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Admin;

/// <summary>
/// Runs an administrative action (ADR-MDA-020). The request carries no script: it is generated again here, and the token
/// of the preview is tied to the hash of that text, so only what the user saw can run. A read-only connection blocks (and
/// audits); the statement is a single DDL, atomic in every dialect, so there is no transaction around it, and it runs
/// without the default time limit (an index on a big table is slow) but cancellable. Nothing goes to the SQL history; the
/// audit trail keeps the action, the hash and the target, never the text.
/// </summary>
internal sealed class ExecuteAdminActionUseCase(
    ISessionManager sessions,
    IStatementClassifier classifier,
    IStatementRiskAnalyzer analyzer,
    IRiskEvaluator evaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits) : IExecuteAdminActionUseCase
{
    public async Task<Result<AdminResultDto>> ExecuteAsync(AdminActionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        var prepared = await AdminSupport.PrepareAsync(handle, request, classifier, analyzer, evaluator, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.IsCancelled ? Result<AdminResultDto>.Cancelled() : prepared.Error!;
        }

        var (script, assessment, destructive) = prepared.Value;
        var hash = AdminSupport.HashOf(script.Text);
        var operation = OperationOf(request.Kind);
        if (assessment.Decision == RiskDecision.Block || handle.Context.ReadOnly)
        {
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.SchemaChange, assessment, false, hash, 1,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, operation));
            return ApplicationErrors.ReadOnlyViolation;
        }

        // Always confirmed (even in development): the preview's "Run" is the confirmation, so it costs no extra click.
        if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.SessionId, hash))
        {
            var ticket = confirmationTokens.Issue(request.SessionId, hash);
            var prompt = new ConfirmationRequestDto(
                ticket.Token, script.Target, StatementIntent.SchemaChange.ToString(), destructive,
                handle.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc);
            return new AdminResultDto(false, ApplicationErrors.ConfirmationRequired.Code, ApplicationErrors.ConfirmationRequired.Message, null, prompt);
        }

        if (handle.Transaction.IsOpen)
        {
            return ApplicationErrors.TransactionOpen;
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            Result<AdminResultDto> outcome;
            try
            {
                var command = new DatabaseCommand(script.Text, new Dictionary<string, object?>(), limits.MaxCommandTimeoutSeconds, false);
                var run = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, linked.Token);
                outcome = run.IsSuccess
                    ? new AdminResultDto(true, null, null, null, null)
                    : run.IsCancelled
                        ? Result<AdminResultDto>.Cancelled()
                        : new AdminResultDto(false, run.Error!.Code, run.Error.Message, AdminErrorKind.Of(run.Error), null);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                outcome = Result<AdminResultDto>.Cancelled();
            }

            var (auditOutcome, errorCode) = outcome.IsFailure
                ? (AuditOutcome.Cancelled, (string?)null)
                : outcome.Value.Applied ? (AuditOutcome.Succeeded, null) : (AuditOutcome.Failed, outcome.Value.ErrorCode);
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.SchemaChange, assessment, true, hash, 1, auditOutcome, errorCode, operation));
            return outcome;
        }
    }

    private static string OperationOf(AdminActionKind kind) => kind switch
    {
        AdminActionKind.CreateTable => "admin.table.create",
        AdminActionKind.RenameTable => "admin.table.rename",
        AdminActionKind.TruncateTable => "admin.table.truncate",
        AdminActionKind.DropTable => "admin.table.drop",
        AdminActionKind.CreateSchema => "admin.schema.create",
        AdminActionKind.DropSchema => "admin.schema.drop",
        AdminActionKind.DropView => "admin.view.drop",
        AdminActionKind.DropObject => "admin.object.drop",
        AdminActionKind.RefreshMaterializedView => "admin.view.refresh",
        AdminActionKind.CreateIndex => "admin.index.create",
        AdminActionKind.VacuumTable => "admin.vacuum.table",
        AdminActionKind.VacuumDatabase => "admin.vacuum.database",
        AdminActionKind.CreateSequence => "admin.sequence.create",
        AdminActionKind.AlterSequence => "admin.sequence.alter",
        _ => "admin.index.drop",
    };
}
