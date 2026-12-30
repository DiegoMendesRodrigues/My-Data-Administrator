using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.ItemEditing;

/// <summary>
/// What a change of one document or key has to pass, the same for both (ADR-MDA-080, ADR-MDA-081): the capability, the read-only
/// profile, a confirmation in every environment tied to the hash of the exact change, one single send and an audit record with
/// only the hash. Neither names of fields or keys nor values are recorded.
/// </summary>
internal sealed record ItemWrite(Guid SessionId, string Capability, string Operation, string Target, string Hash, bool Destructive);

internal static class ItemWriteGate
{
    /// <summary>Canonical and length-prefixed: two different changes never give the same hash.</summary>
    public static string Hash(params string?[] parts)
    {
        var text = new StringBuilder();
        foreach (var value in parts)
        {
            text.Append(value is null ? "~" : value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value).Append('|');
        }

        return TextHash.Sha256(text.ToString());
    }

    public static Result<SessionHandle> Session(ISessionManager sessions, Guid sessionId, string capability)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        return handle.Capabilities.GetState(capability).IsUsable() ? handle : ApplicationErrors.CapabilityUnsupported(capability);
    }

    /// <summary>Assesses the write and refuses it, with a record, on a read-only profile.</summary>
    public static async Task<Result<RiskAssessment>> AssessAsync(
        SessionHandle handle, ItemWrite write, IRiskEvaluator riskEvaluator, AuditRecorder audit)
    {
        var assessment = riskEvaluator.Evaluate(new RiskRequest(
            StatementIntent.Write,
            new SqlRiskFacts(write.Destructive ? StatementRisk.Destructive : StatementRisk.None, write.Target),
            handle.Context.Environment,
            handle.Context.ReadOnly));
        if (assessment.Decision == RiskDecision.Block || handle.Context.ReadOnly)
        {
            await audit.RecordAsync(Entry(handle, write, assessment, false, AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code));
            return ApplicationErrors.ReadOnlyViolation;
        }

        return assessment;
    }

    public static ConfirmationRequestDto Confirmation(
        SessionHandle handle, ItemWrite write, RiskAssessment assessment, IConfirmationTokens tokens)
    {
        var ticket = tokens.Issue(write.SessionId, write.Hash);
        return new ConfirmationRequestDto(
            ticket.Token, assessment.Target, StatementIntent.Write.ToString(), write.Destructive,
            handle.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc);
    }

    /// <summary>
    /// Sends a confirmed change once. The caller's token is honoured only before the send: once the write leaves, only the
    /// time limit stops the wait, and then the result is unknown.
    /// </summary>
    public static async Task<Result<Unit>> ApplyAsync(
        ISessionManager sessions,
        IRiskEvaluator riskEvaluator,
        IConfirmationTokens tokens,
        AuditRecorder audit,
        QueryExecutionLimits limits,
        TimeProvider timeProvider,
        ItemWrite write,
        string? token,
        Func<SessionHandle, CancellationToken, Task<Result<Unit>>> send,
        CancellationToken cancellationToken,
        TimeSpan? timeLimit = null)
    {
        var session = Session(sessions, write.SessionId, write.Capability);
        if (session.IsFailure)
        {
            return session.Error!;
        }

        var handle = session.Value;
        var assessed = await AssessAsync(handle, write, riskEvaluator, audit);
        if (assessed.IsFailure)
        {
            return assessed.Error!;
        }

        if (token is null || !tokens.TryConsume(token, write.SessionId, write.Hash))
        {
            return ApplicationErrors.ConfirmationRequired;
        }

        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            Result<Unit> outcome;
            if (cancellationToken.IsCancellationRequested)
            {
                outcome = Error.Cancelled;
            }
            else
            {
                using var timeout = new CancellationTokenSource(
                    timeLimit ?? TimeSpan.FromSeconds(limits.DefaultCommandTimeoutSeconds), timeProvider);
                try
                {
                    outcome = await send(handle, timeout.Token);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // Something was sent or about to be: never report it as not done.
                    outcome = ItemEditErrors.ResultUnknown;
                }
            }

            var result = outcome.IsFailure ? outcome.Error!.Code : null;
            await audit.RecordAsync(Entry(
                handle, write, assessed.Value, true,
                result is null ? AuditOutcome.Succeeded : outcome.IsCancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, result));
            return outcome;
        }
    }

    private static AuditEntry Entry(
        SessionHandle handle, ItemWrite write, RiskAssessment assessment, bool confirmed, AuditOutcome outcome, string? error) =>
        new(handle.Context, Guid.NewGuid(), StatementIntent.Write, assessment, confirmed, write.Hash, 1, outcome, error, write.Operation);
}
