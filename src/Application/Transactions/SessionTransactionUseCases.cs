using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Transactions;

/// <summary>Turns automatic commit off and ends the manual transaction (ADR-MDA-089). No confirmation: the changes were judged when they ran.</summary>
internal sealed class SessionTransactionUseCases(ISessionManager sessions, TransactionAudit audit) : ISessionTransactionUseCases
{
    public Result<SessionTransactionDto> Get(Guid sessionId) =>
        sessions.TryGet(new SessionId(sessionId), out var handle) ? Describe(handle) : ApplicationErrors.SessionNotFound;

    public Result<SessionTransactionDto> SetManual(Guid sessionId, bool manual, string? isolationLevel)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Transaction.IsOpen)
        {
            return ApplicationErrors.TransactionOpen;
        }

        if (manual && handle.Context.ReadOnly)
        {
            return ApplicationErrors.ReadOnlyViolation;
        }

        if (manual && !Supported(handle))
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.Transactions);
        }

        handle.Transaction.Manual = manual;
        handle.Transaction.IsolationLevel = string.IsNullOrWhiteSpace(isolationLevel) ? null : isolationLevel;
        return Describe(handle);
    }

    public Task<Result<SessionTransactionDto>> CommitAsync(Guid sessionId, CancellationToken cancellationToken) =>
        EndAsync(sessionId, commit: true, cancellationToken);

    public Task<Result<SessionTransactionDto>> RollbackAsync(Guid sessionId, CancellationToken cancellationToken) =>
        EndAsync(sessionId, commit: false, cancellationToken);

    private async Task<Result<SessionTransactionDto>> EndAsync(Guid sessionId, bool commit, CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle) || !handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using var tracked = operation;
        if (!handle.Transaction.IsOpen)
        {
            return ApplicationErrors.NoTransaction;
        }

        Error? error;
        if (commit)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Result<SessionTransactionDto>.Cancelled();
            }

            error = await SessionTransactions.CommitAsync(handle.Session, CancellationToken.None);
        }
        else
        {
            var undone = await handle.Session.RollbackAsync(CancellationToken.None);
            error = undone.IsSuccess ? null : undone.Error;
        }

        // Whatever the answer, the session has no transaction anymore: a failed commit was rolled back or is unknown.
        handle.Transaction.Closed();
        await audit.RecordAsync(
            handle, commit ? TransactionAudit.Commit : TransactionAudit.Rollback,
            error is null ? AuditOutcome.Succeeded : AuditOutcome.Failed, error?.Code);
        return error is null ? Describe(handle) : error;
    }

    private static bool Supported(SessionHandle handle) =>
        !handle.Context.ReadOnly && handle.Capabilities.GetState(CapabilityKeys.Transactions).IsUsable();

    private static SessionTransactionDto Describe(SessionHandle handle) => new(
        Supported(handle), handle.Transaction.Manual, handle.Transaction.IsolationLevel, handle.Transaction.OpenedAt, handle.Transaction.Statements);
}

/// <summary>Audits how manual transactions end, without any text (ADR-MDA-089).</summary>
internal sealed class TransactionAudit(AuditRecorder recorder, IRiskEvaluator evaluator, IStatementRiskAnalyzer analyzer)
{
    public const string Commit = "transaction.commit";
    public const string Rollback = "transaction.rollback";
    public const string Lost = "transaction.lost";

    public Task RecordAsync(SessionHandle handle, string operation, AuditOutcome outcome, string? errorCode)
    {
        var assessment = evaluator.Evaluate(new RiskRequest(
            StatementIntent.Write, analyzer.Analyze(handle.Context.ConnectorId.Value, "COMMIT"), handle.Context.Environment, false));
        return recorder.RecordAsync(new AuditEntry(
            handle.Context, Guid.NewGuid(), StatementIntent.Write, assessment, false, string.Empty, handle.Transaction.Statements,
            outcome, errorCode, operation));
    }
}
