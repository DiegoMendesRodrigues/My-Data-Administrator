using System.Collections.Concurrent;
using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Debugging;

/// <summary>A debugging in progress, with the two sessions that belong only to it.</summary>
internal sealed record ActiveDebug(
    IDebugRun Run, SessionHandle Target, SessionHandle Control, RiskAssessment Assessment, bool Confirmed, string Hash);

/// <summary>The debuggings in progress; they live longer than the scope of one action.</summary>
internal sealed class DebugSessionRegistry
{
    private readonly ConcurrentDictionary<Guid, ActiveDebug> _active = new();

    public void Add(Guid id, ActiveDebug debug) => _active[id] = debug;

    public ActiveDebug? Find(Guid id) => _active.GetValueOrDefault(id);

    public ActiveDebug? Take(Guid id) => _active.TryRemove(id, out var debug) ? debug : null;
}

/// <summary>
/// Running a routine under the debugger is an administrative command: a read-only connection blocks it, production asks, and
/// the audit trail keeps only that it happened.
/// </summary>
internal sealed class RoutineDebugUseCases(
    ISessionManager sessions,
    IRoutineInstrumenter instrumenter,
    IRiskEvaluator evaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    DebugSessionRegistry registry) : IRoutineDebugUseCases
{
    private static Error Ended => Error.Conflict("debug.ended", "The debugging already ended.");

    public async Task<Result<DebugRoutineDto>> InspectAsync(Guid sessionId, string objectId, CancellationToken cancellationToken)
    {
        var found = Find(sessionId);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var (handle, provider) = found.Value;
        var read = await provider.InspectAsync(handle.Session, objectId, cancellationToken);
        if (read.IsFailure)
        {
            return read.Error;
        }

        var routine = read.Value;
        // Marking the body here refuses what the debugger does not understand before the user fills anything.
        var marked = instrumenter.Instrument(routine.Body, routine.VariableNames, (_, _) => "true");
        return marked.IsFailure
            ? marked.Error
            : new DebugRoutineDto(routine.Name, routine.Body, marked.Value.Lines, routine.Parameters, routine.ValuesHidden, routine.Warnings, routine.Instrumented);
    }

    public async Task<Result<DebugStartDto>> StartAsync(DebugStartRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = Find(request.SessionId);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var (handle, provider) = found.Value;
        var read = await provider.InspectAsync(handle.Session, request.ObjectId, cancellationToken);
        if (read.IsFailure)
        {
            return read.Error;
        }

        var routine = read.Value;
        var production = handle.Context.Environment == EnvironmentKind.Production;
        var assessment = evaluator.Evaluate(new RiskRequest(
            StatementIntent.Administrative, new SqlRiskFacts(StatementRisk.None, routine.Name), handle.Context.Environment, handle.Context.ReadOnly));
        var hash = TextHash.Sha256(routine.Definition + string.Concat(request.Arguments.Select(a => a.UseDefault ? "\u0001" : "\u0002" + a.Value)));
        if (assessment.Decision == RiskDecision.Block || handle.Context.ReadOnly)
        {
            await RecordAsync(handle.Context, assessment, false, hash, AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, "debug.session");
            return ApplicationErrors.ReadOnlyViolation;
        }

        var confirmed = assessment.Decision == RiskDecision.Confirm;
        if (confirmed && (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.SessionId, hash)))
        {
            var ticket = confirmationTokens.Issue(request.SessionId, hash);
            return new DebugStartDto(null, new ConfirmationRequestDto(
                ticket.Token, routine.Name, StatementIntent.Administrative.ToString(), false, production, ticket.ExpiresAtUtc));
        }

        var target = await sessions.OpenAsync(handle.Context.ConnectionId, handle.Context.DatabaseOrCatalog, cancellationToken);
        if (target.IsFailure)
        {
            return target.Error;
        }

        var control = await sessions.OpenAsync(handle.Context.ConnectionId, handle.Context.DatabaseOrCatalog, cancellationToken);
        if (control.IsFailure)
        {
            await CloseAsync(target.Value);
            return control.Error;
        }

        var started = await provider.StartAsync(
            target.Value.Session,
            control.Value.Session,
            routine,
            request.Arguments,
            probe => instrumenter.Instrument(routine.Body, routine.VariableNames, probe),
            cancellationToken);
        if (started.IsFailure)
        {
            await CloseAsync(target.Value);
            await CloseAsync(control.Value);
            return started.Error;
        }

        var id = Guid.NewGuid();
        registry.Add(id, new ActiveDebug(started.Value, target.Value, control.Value, assessment, confirmed, hash));
        return new DebugStartDto(id, null);
    }

    public async Task<Result<DebugStop>> ResumeAsync(
        Guid debugId, DebugCommand command, IReadOnlyCollection<int> breakpoints, CancellationToken cancellationToken)
    {
        if (registry.Find(debugId) is not { } debug)
        {
            return Ended;
        }

        debug.Run.SetBreakpoints(breakpoints);
        var stop = await debug.Run.ResumeAsync(command, cancellationToken);
        if (stop.IsFailure)
        {
            await EndAsync(debugId, commit: false, stop.IsCancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, stop.Error?.Code);
        }

        return stop;
    }

    public void SetBreakpoints(Guid debugId, IReadOnlyCollection<int> breakpoints) => registry.Find(debugId)?.Run.SetBreakpoints(breakpoints);

    public void Pause(Guid debugId) => registry.Find(debugId)?.Run.Pause();

    public Task<Result<Unit>> FinishAsync(Guid debugId, bool commit, CancellationToken cancellationToken) =>
        EndAsync(debugId, commit, AuditOutcome.Succeeded, null);

    private async Task<Result<Unit>> EndAsync(Guid debugId, bool commit, AuditOutcome outcome, string? errorCode)
    {
        if (registry.Take(debugId) is not { } debug)
        {
            return commit ? Ended : Unit.Value;
        }

        // Once asked to keep the changes, a cancellation would only hide what happened on the server.
        var finished = await debug.Run.FinishAsync(commit, CancellationToken.None);
        if (commit && finished.IsFailure && finished.Error.Code != "debug.not_finished")
        {
            finished = finished.Error with { Code = SessionTransactions.CommitUnknown };
        }

        await RecordAsync(
            debug.Target.Context, debug.Assessment, debug.Confirmed, debug.Hash,
            finished.IsFailure ? AuditOutcome.Failed : outcome,
            finished.IsFailure ? finished.Error.Code : errorCode,
            commit ? "debug.session.commit" : "debug.session");
        await CloseAsync(debug.Target);
        await CloseAsync(debug.Control);
        return finished;
    }

    private Task RecordAsync(
        ConnectionContext context, RiskAssessment assessment, bool confirmed, string hash, AuditOutcome outcome, string? errorCode,
        string operation) =>
        auditRecorder.RecordAsync(new AuditEntry(
            context, Guid.NewGuid(), StatementIntent.Administrative, assessment, confirmed, hash, 1, outcome, errorCode, operation));

    private async Task CloseAsync(SessionHandle handle) => await sessions.CloseAsync(handle.Session.Descriptor.SessionId, CancellationToken.None);

    private Result<(SessionHandle Handle, IRoutineDebugProvider Provider)> Find(Guid sessionId)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        return handle.Connector.Debugger is { } provider
            ? (handle, provider)
            : Error.Unsupported("debug.unsupported", "This database has no debugger.");
    }
}
