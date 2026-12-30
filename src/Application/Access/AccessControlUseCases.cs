using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.Monitoring;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Access;

/// <summary>
/// Reads the server's catalog about users, roles and privileges (ADR-MDA-069). The reads never touch the SQL history, and the
/// application never computes an effective privilege: it shows what was granted and to whom.
/// </summary>
internal sealed class AccessControlUseCases(
    ISessionManager sessions,
    IRiskEvaluator evaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits,
    TimeProvider timeProvider) : IAccessControlUseCases
{
    internal const int MaxPrivileges = IAccessControlProvider.MaxPrivileges;

    private static readonly Error NotSupported = Error.Unsupported("access.unsupported", "This connector does not show users and roles.");

    private const string Operation = "access.apply";

    private const int MaxSteps = 500;

    // Ties a password to the preview without ever keeping a hash of a text that holds it (ADR-MDA-069).
    private static readonly byte[] PasswordKey = RandomNumberGenerator.GetBytes(32);

    public Task<Result<AccessFeatures>> GetFeaturesAsync(Guid sessionId, CancellationToken cancellationToken) =>
        WithSessionAsync<AccessFeatures>(sessionId, (_, provider, _) => Task.FromResult<Result<AccessFeatures>>(provider.Features), cancellationToken);

    public Task<Result<AccessPreviewDto>> PreviewAsync(Guid sessionId, IReadOnlyList<AccessChange> changes, CancellationToken cancellationToken) =>
        WithSessionAsync<AccessPreviewDto>(sessionId, async (handle, provider, token) =>
        {
            var plan = await PlanAsync(handle, provider, changes, token);
            if (plan.IsFailure)
            {
                return plan.IsCancelled ? Result<AccessPreviewDto>.Cancelled() : plan.Error!;
            }

            var (steps, hash, destructive) = plan.Value;
            var warnings = await WarningsAsync(handle, provider, changes, steps, token);
            var ticket = confirmationTokens.Issue(sessionId, hash);
            var prompt = new ConfirmationRequestDto(
                ticket.Token, Target(changes), StatementIntent.Administrative.ToString(), destructive,
                handle.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc);
            return new AccessPreviewDto(
                [.. steps.Select(s => s.Masked)], destructive, IsAtomic(provider, steps), warnings, prompt);
        }, cancellationToken);

    public Task<Result<AccessApplyResultDto>> ApplyAsync(
        Guid sessionId, IReadOnlyList<AccessChange> changes, string confirmationToken, CancellationToken cancellationToken) =>
        WithSessionAsync<AccessApplyResultDto>(sessionId, async (handle, provider, token) =>
        {
            var plan = await PlanAsync(handle, provider, changes, token);
            if (plan.IsFailure)
            {
                return plan.IsCancelled ? Result<AccessApplyResultDto>.Cancelled() : plan.Error!;
            }

            var (steps, hash, destructive) = plan.Value;
            var assessment = evaluator.Evaluate(new RiskRequest(
                StatementIntent.Administrative,
                new SqlRiskFacts(destructive ? StatementRisk.Destructive : StatementRisk.None, Target(changes)),
                handle.Context.Environment,
                handle.Context.ReadOnly));
            var scriptHash = TextHash.Sha256(string.Join('\n', steps.Select(s => s.Masked)));
            if (handle.Transaction.IsOpen)
            {
                return ApplicationErrors.TransactionOpen;
            }

            if (assessment.Decision == RiskDecision.Block || handle.Context.ReadOnly)
            {
                await auditRecorder.RecordAsync(new AuditEntry(
                    handle.Context, Guid.NewGuid(), StatementIntent.Administrative, assessment, false, scriptHash, steps.Count,
                    AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, Operation));
                return ApplicationErrors.ReadOnlyViolation;
            }

            if (!confirmationTokens.TryConsume(confirmationToken, sessionId, hash))
            {
                return ApplicationErrors.ConfirmationRequired;
            }

            Result<AccessApplyResultDto> outcome;
            try
            {
                outcome = await RunAsync(handle, provider, steps, changes, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                outcome = Result<AccessApplyResultDto>.Cancelled();
            }

            var (auditOutcome, errorCode) = outcome.IsFailure
                ? (outcome.IsCancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, outcome.IsCancelled ? null : outcome.Error?.Code)
                : outcome.Value.Applied ? (AuditOutcome.Succeeded, null) : (AuditOutcome.Failed, outcome.Value.ErrorCode);
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.Administrative, assessment, true, scriptHash, steps.Count,
                auditOutcome, errorCode, Operation));
            return outcome;
        }, cancellationToken);

    private static Task<Result<IReadOnlyList<Dictionary<string, object?>>>> RowsAsync(
        SessionHandle handle, IAccessControlProvider provider, DatabaseCommand command, CancellationToken cancellationToken) =>
        provider is IDirectAccessControlProvider direct
            ? direct.ReadAsync(handle.Session, command, cancellationToken)
            : MonitoringUseCases.ReadRowsAsync(handle, command, cancellationToken);

    private async Task<Result<(IReadOnlyList<AccessStep> Steps, string Hash, bool Destructive)>> PlanAsync(
        SessionHandle handle, IAccessControlProvider provider, IReadOnlyList<AccessChange> changes, CancellationToken cancellationToken)
    {
        if (changes.Count == 0)
        {
            return Error.Validation("access.nothing", "There is no change to apply.");
        }

        string? settings = null;
        if (provider.BuildSettingsCommand() is { } command)
        {
            var read = await RowsAsync(handle, provider, command, cancellationToken);
            if (read.IsFailure)
            {
                return read.IsCancelled ? Result<(IReadOnlyList<AccessStep>, string, bool)>.Cancelled() : read.Error!;
            }

            settings = read.Value.Count > 0 ? Convert.ToString(read.Value[0].Values.First(), CultureInfo.InvariantCulture) : null;
        }

        var built = provider.BuildScript(changes, settings);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (built.Value.Count > MaxSteps)
        {
            return Error.Validation("access.too_many", "More than 500 commands; apply in smaller groups.");
        }

        var bound = new StringBuilder(string.Join('\n', built.Value.Select(s => s.Masked)));
        foreach (var password in changes.Select(c => c.Password).OfType<NewPassword>())
        {
            bound.Append('\n').Append(Convert.ToHexString(HMACSHA256.HashData(PasswordKey, Encoding.UTF8.GetBytes(password.Value))));
        }

        var destructive = changes.Any(c => c.Kind is AccessChangeKind.DropPrincipal or AccessChangeKind.RevokeRole or AccessChangeKind.RevokePrivilege);
        return (built.Value, TextHash.Sha256(bound.ToString()), destructive);
    }

    private async Task<Result<AccessApplyResultDto>> RunAsync(
        SessionHandle handle, IAccessControlProvider provider, IReadOnlyList<AccessStep> steps, IReadOnlyList<AccessChange> changes,
        CancellationToken cancellationToken)
    {
        var atomic = IsAtomic(provider, steps);
        if (atomic)
        {
            var begun = await handle.Session.BeginTransactionAsync(new TransactionOptions(null, false), cancellationToken);
            if (begun.IsFailure)
            {
                return begun.IsCancelled ? Result<AccessApplyResultDto>.Cancelled() : begun.Error!;
            }
        }

        var done = 0;
        var committed = false;
        try
        {
            foreach (var step in steps)
            {
                var run = await StepAsync(handle, provider, step, cancellationToken);
                if (run.IsFailure)
                {
                    return run.IsCancelled
                        ? Result<AccessApplyResultDto>.Cancelled()
                        : new AccessApplyResultDto(false, atomic ? 0 : done, steps.Count, run.Error!.Code, Scrub(run.Error.Message, changes));
                }

                done++;
            }

            if (atomic)
            {
                committed = true;
                if (await SessionTransactions.CommitAsync(handle.Session, cancellationToken) is { } refused)
                {
                    return new AccessApplyResultDto(false, 0, steps.Count, refused.Code, Scrub(refused.Message, changes));
                }
            }

            return new AccessApplyResultDto(true, done, steps.Count, null, null);
        }
        finally
        {
            if (atomic && !committed)
            {
                await SessionTransactions.RollbackQuietlyAsync(handle.Session);
            }
        }
    }

    private async Task<Result<Unit>> StepAsync(
        SessionHandle handle, IAccessControlProvider provider, AccessStep step, CancellationToken cancellationToken)
    {
        if (provider is IDirectAccessControlProvider direct)
        {
            return await direct.RunAsync(handle.Session, step, cancellationToken);
        }

        var command = new DatabaseCommand(step.Text, new Dictionary<string, object?>(), limits.MaxCommandTimeoutSeconds, false);
        var run = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, cancellationToken);
        return run.IsSuccess ? Unit.Value : run.IsCancelled ? Result<Unit>.Cancelled() : run.Error!;
    }

    // A server may quote the command in its message; a password never goes on.
    private static string Scrub(string message, IReadOnlyList<AccessChange> changes) =>
        changes.Any(c => c.Password is { Value.Length: > 0 }) && (message.Contains("PASSWORD", StringComparison.OrdinalIgnoreCase)
            || message.Contains("IDENTIFIED", StringComparison.OrdinalIgnoreCase)
            || changes.Any(c => c.Password is { Value.Length: > 0 } p && message.Contains(p.Value, StringComparison.Ordinal)))
            ? "The server refused a command that carries a password; its message is not shown."
            : message;

    private static bool IsAtomic(IAccessControlProvider provider, IReadOnlyList<AccessStep> steps) =>
        provider.Features.TransactionalChanges && steps.All(s => s.Transactional);

    private static string Target(IReadOnlyList<AccessChange> changes) =>
        string.Join(", ", changes.Select(c => c.Principal).Distinct(StringComparer.Ordinal));

    private async Task<IReadOnlyList<AccessWarningKind>> WarningsAsync(
        SessionHandle handle, IAccessControlProvider provider, IReadOnlyList<AccessChange> changes, IReadOnlyList<AccessStep> steps,
        CancellationToken cancellationToken)
    {
        var warnings = new SortedSet<AccessWarningKind>();
        var rows = await RowsAsync(handle, provider, provider.BuildPrincipalsCommand(), cancellationToken);
        var memberships = await RowsAsync(handle, provider, provider.BuildMembershipsCommand(), cancellationToken);
        var principals = rows.IsSuccess ? rows.Value.Select(Principal).ToList() : [];

        // Who the connection is: the current user, its login and every role it belongs to.
        var own = principals.Where(p => p.IsCurrent).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var grew = memberships.IsSuccess; grew;)
        {
            grew = false;
            foreach (var row in memberships.Value)
            {
                if (own.Contains(MonitoringUseCases.Text(row, "member_name") ?? string.Empty))
                {
                    grew |= own.Add(MonitoringUseCases.Text(row, "role_name") ?? string.Empty);
                }
            }
        }

        foreach (var change in changes)
        {
            var removes = change.Kind is AccessChangeKind.DropPrincipal or AccessChangeKind.RevokeRole or AccessChangeKind.RevokePrivilege
                || change is { Kind: AccessChangeKind.AlterPrincipal, Options.CanLogin: false };
            if (removes && own.Contains(change.Principal))
            {
                warnings.Add(AccessWarningKind.OwnAccess);
            }

            var before = principals.FirstOrDefault(p => p.Name == change.Principal && p.Scope == change.Scope);
            if (change is { Kind: AccessChangeKind.AlterPrincipal, Options.CanLogin: false } && before?.CanLogin == true)
            {
                warnings.Add(AccessWarningKind.LosesLogin);
            }

            if (change.Kind == AccessChangeKind.DropPrincipal)
            {
                warnings.Add(AccessWarningKind.Drop);
            }

            if (string.Equals(change.Principal, "public", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add(AccessWarningKind.Public);
            }

            var endsSuper = change.Kind == AccessChangeKind.DropPrincipal || change is { Kind: AccessChangeKind.AlterPrincipal, Options.Superuser: false };
            if (endsSuper && before?.Superuser == true && principals.Count(p => p.Superuser && p.CanLogin) <= 1)
            {
                warnings.Add(AccessWarningKind.LastSuperuser);
            }
        }

        if (provider.Features.SaveNeeded)
        {
            warnings.Add(AccessWarningKind.NotSaved);
        }

        if (!IsAtomic(provider, steps) && steps.Count > 1)
        {
            warnings.Add(AccessWarningKind.Partial);
        }

        return [.. warnings];
    }

    public Task<Result<IReadOnlyList<PrincipalDto>>> ListPrincipalsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        WithSessionAsync<IReadOnlyList<PrincipalDto>>(sessionId, async (handle, provider, token) =>
        {
            var rows = await RowsAsync(handle, provider, provider.BuildPrincipalsCommand(), token);
            return rows.IsFailure
                ? rows.IsCancelled ? Result<IReadOnlyList<PrincipalDto>>.Cancelled() : rows.Error!
                : rows.Value.Select(Principal).ToArray();
        }, cancellationToken);

    public Task<Result<PrincipalDetailsDto>> GetPrincipalAsync(Guid sessionId, string name, string? scope, CancellationToken cancellationToken) =>
        WithSessionAsync<PrincipalDetailsDto>(sessionId, async (handle, provider, token) =>
        {
            var principals = await RowsAsync(handle, provider, provider.BuildPrincipalsCommand(), token);
            if (principals.IsFailure)
            {
                return principals.IsCancelled ? Result<PrincipalDetailsDto>.Cancelled() : principals.Error!;
            }

            var principal = principals.Value.Select(Principal).FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal) && p.Scope == scope);
            if (principal is null)
            {
                return Error.Validation("access.not_found", "The server no longer has this user or role.");
            }

            var memberships = await RowsAsync(handle, provider, provider.BuildMembershipsCommand(), token);
            if (memberships.IsFailure)
            {
                return memberships.IsCancelled ? Result<PrincipalDetailsDto>.Cancelled() : memberships.Error!;
            }

            var grants = await RowsAsync(handle, provider, provider.BuildPrivilegesCommand(name, scope), token);
            if (grants.IsFailure)
            {
                return grants.IsCancelled ? Result<PrincipalDetailsDto>.Cancelled() : grants.Error!;
            }

            var privileges = grants.Value.Take(MaxPrivileges).Select(row =>
            {
                var grantee = MonitoringUseCases.Text(row, "grantee") ?? string.Empty;
                return new PrivilegeDto(
                    MonitoringUseCases.Text(row, "object_type") ?? string.Empty,
                    MonitoringUseCases.Text(row, "schema_name"),
                    MonitoringUseCases.Text(row, "object_name"),
                    MonitoringUseCases.Text(row, "privilege") ?? string.Empty,
                    MonitoringUseCases.Number(row, "grantable") == 1,
                    grantee,
                    string.Equals(grantee, name, StringComparison.Ordinal));
            }).ToArray();
            var truncated = grants.Value.Count > MaxPrivileges;

            var memberOf = memberships.Value.Where(m => MonitoringUseCases.Text(m, "member_name") == name && InScope(m, scope))
                .Select(m => new MembershipDto(MonitoringUseCases.Text(m, "role_name") ?? string.Empty, MonitoringUseCases.Number(m, "admin_option") == 1));
            var members = memberships.Value.Where(m => MonitoringUseCases.Text(m, "role_name") == name && InScope(m, scope))
                .Select(m => new MembershipDto(MonitoringUseCases.Text(m, "member_name") ?? string.Empty, MonitoringUseCases.Number(m, "admin_option") == 1));
            return new PrincipalDetailsDto(principal, memberOf.ToArray(), members.ToArray(), privileges, truncated, timeProvider.GetUtcNow());
        }, cancellationToken);

    private static PrincipalDto Principal(Dictionary<string, object?> row) => new(
        MonitoringUseCases.Text(row, "name") ?? string.Empty,
        Flag(row, "can_login"), Flag(row, "superuser"), Flag(row, "create_db"), Flag(row, "create_role"), Flag(row, "replication"),
        Flag(row, "inherit"), MonitoringUseCases.Number(row, "connection_limit"), MonitoringUseCases.Text(row, "valid_until"),
        Flag(row, "is_current"), Flag(row, "is_system"), MonitoringUseCases.Text(row, "scope"), Flag(row, "is_role"));

    // Server and database memberships are two different lists on SQL Server.
    private static bool InScope(Dictionary<string, object?> membership, string? scope) =>
        scope is null || MonitoringUseCases.Text(membership, "scope") is not { } of
        || of == (scope is PrincipalScopes.Login or PrincipalScopes.ServerRole ? PrincipalScopes.ServerRole : PrincipalScopes.DatabaseRole);

    private static bool Flag(Dictionary<string, object?> row, string name) => MonitoringUseCases.Number(row, name) == 1;

    private async Task<Result<T>> WithSessionAsync<T>(
        Guid sessionId,
        Func<SessionHandle, IAccessControlProvider, CancellationToken, Task<Result<T>>> read,
        CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.AccessControl is not { } provider)
        {
            return NotSupported;
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                return await read(handle, provider, linked.Token);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<T>.Cancelled();
            }
        }
    }
}
