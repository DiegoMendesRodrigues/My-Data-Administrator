using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Admin;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Catalog;

/// <summary>
/// The catalog folders (ADR-MDA-071). Reads go to the connector and never touch the SQL history. A change is previewed with
/// every secret masked, is refused (and audited) on a read-only profile, always asks for confirmation with a token tied to the
/// hash of the statement, runs without a transaction and is audited as <c>catalog.&lt;folder&gt;.&lt;action&gt;</c> without its text.
/// </summary>
internal sealed class CatalogUseCases(
    ISessionManager sessions,
    IStatementClassifier classifier,
    IRiskEvaluator evaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits) : ICatalogUseCases
{
    private static readonly Error Unsupported = Error.Unsupported("catalog.unsupported", "This connector does not have this folder.");

    public IReadOnlyList<CatalogFolder> Folders(Guid sessionId) =>
        sessions.TryGet(new SessionId(sessionId), out var handle) && handle.Connector.Catalog is { } catalog ? catalog.Folders : [];

    public Task<Result<CatalogListing>> ListAsync(Guid sessionId, CatalogFolderKind folder, CancellationToken cancellationToken) =>
        WithSessionAsync(sessionId, folder, cancellationToken, (handle, catalog, token) => catalog.ListAsync(handle.Session, folder, token));

    public Task<Result<string?>> GetDefinitionAsync(Guid sessionId, CatalogFolderKind folder, string itemKey, CancellationToken cancellationToken) =>
        WithSessionAsync(sessionId, folder, cancellationToken, async (handle, catalog, token) =>
        {
            var item = await FindAsync(handle, catalog, folder, itemKey, token);
            if (item.IsFailure)
            {
                return item.IsCancelled ? Result<string?>.Cancelled() : item.Error!;
            }

            return await catalog.GetDefinitionAsync(handle.Session, folder, item.Value, token);
        });

    public async Task<Result<CatalogPreviewDto>> PreviewAsync(CatalogActionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var prepared = await PrepareAsync(request, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.IsCancelled ? Result<CatalogPreviewDto>.Cancelled() : prepared.Error!;
        }

        var (handle, script, assessment) = prepared.Value;
        if (IsCopyOnly(handle, request))
        {
            return new CatalogPreviewDto(script.DisplayText, script.Target, false, false, false, null, CopyOnly: true);
        }

        var blocked = assessment.Decision == RiskDecision.Block || handle.Context.ReadOnly;
        var production = handle.Context.Environment == EnvironmentKind.Production;
        ConfirmationRequestDto? confirmation = null;
        if (!blocked)
        {
            var ticket = confirmationTokens.Issue(request.SessionId, AdminSupport.HashOf(script.Text));
            confirmation = new ConfirmationRequestDto(
                ticket.Token, script.Target, StatementIntent.Administrative.ToString(), script.Destructive, production, ticket.ExpiresAtUtc);
        }

        return new CatalogPreviewDto(script.DisplayText, script.Target, script.Destructive, production, blocked, confirmation);
    }

    public async Task<Result<CatalogResultDto>> ExecuteAsync(CatalogActionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var prepared = await PrepareAsync(request, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.IsCancelled ? Result<CatalogResultDto>.Cancelled() : prepared.Error!;
        }

        var (handle, script, assessment) = prepared.Value;
        if (IsCopyOnly(handle, request))
        {
            return Error.Unsupported("catalog.copy_only", "This command is only copied; run it outside the application.");
        }

        var hash = AdminSupport.HashOf(script.Text);
        var operation = OperationOf(request.Folder, request.Action);
        if (handle.Transaction.IsOpen)
        {
            return ApplicationErrors.TransactionOpen;
        }

        if (assessment.Decision == RiskDecision.Block || handle.Context.ReadOnly)
        {
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.Administrative, assessment, false, hash, 1,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, operation));
            return ApplicationErrors.ReadOnlyViolation;
        }

        if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.SessionId, hash))
        {
            var ticket = confirmationTokens.Issue(request.SessionId, hash);
            var prompt = new ConfirmationRequestDto(
                ticket.Token, script.Target, StatementIntent.Administrative.ToString(), script.Destructive,
                handle.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc);
            return new CatalogResultDto(false, ApplicationErrors.ConfirmationRequired.Code, ApplicationErrors.ConfirmationRequired.Message, null, prompt);
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            Result<CatalogResultDto> outcome;
            try
            {
                var run = await ApplyAsync(handle, request, script, linked.Token);
                outcome = run.IsSuccess
                    ? new CatalogResultDto(true, null, null, null, null)
                    : run.IsCancelled
                        ? Result<CatalogResultDto>.Cancelled()
                        : new CatalogResultDto(false, run.Error!.Code, Scrub(run.Error.Message, request, handle), AdminErrorKind.Of(run.Error), null);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                outcome = Result<CatalogResultDto>.Cancelled();
            }

            var (auditOutcome, errorCode) = outcome.IsFailure
                ? (AuditOutcome.Cancelled, (string?)null)
                : outcome.Value.Applied ? (AuditOutcome.Succeeded, null) : (AuditOutcome.Failed, outcome.Value.ErrorCode);
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.Administrative, assessment, true, hash, 1, auditOutcome, errorCode, operation));
            return outcome;
        }
    }

    private static bool IsCopyOnly(SessionHandle handle, CatalogActionRequest request) =>
        handle.Connector.Catalog?.Folders
            .FirstOrDefault(f => f.Kind == request.Folder)?.Actions
            .FirstOrDefault(a => a.Kind == request.Action)?.CopyOnly == true;

    private async Task<Result<Unit>> ApplyAsync(
        SessionHandle handle, CatalogActionRequest request, CatalogScript script, CancellationToken cancellationToken)
    {
        var catalog = handle.Connector.Catalog!;
        if (catalog.RunsThroughDriver(request.Folder, request.Action))
        {
            return await sessions.WithConnectionOptionsAsync(
                handle.Session.Descriptor.SessionId,
                options => catalog.RunThroughDriverAsync(options, request.Folder, request.Action, request.Values, cancellationToken),
                cancellationToken);
        }

        var command = new DatabaseCommand(script.Text, new Dictionary<string, object?>(), limits.MaxCommandTimeoutSeconds, false);
        var run = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, cancellationToken);
        return run.IsSuccess ? Unit.Value : run.IsCancelled ? Result<Unit>.Cancelled() : run.Error!;
    }

    // A server may echo the statement in its error: no secret of the form may reach the screen.
    private static string Scrub(string message, CatalogActionRequest request, SessionHandle handle)
    {
        var secrets = handle.Connector.Catalog?.Folders
            .FirstOrDefault(f => f.Kind == request.Folder)?.Actions
            .FirstOrDefault(a => a.Kind == request.Action)?.Parameters
            .Where(p => p.Type == CatalogParameterType.Secret)
            .Select(p => request.Values.GetValueOrDefault(p.Name))
            .Where(v => !string.IsNullOrEmpty(v)) ?? [];
        return secrets.Aggregate(message, (text, secret) => text.Replace(secret!, "********", StringComparison.Ordinal)
            .Replace(secret!.Replace("'", "''", StringComparison.Ordinal), "********", StringComparison.Ordinal));
    }

    /// <summary>The audit operation of an action, for example <c>catalog.event_triggers.drop</c>.</summary>
    internal static string OperationOf(CatalogFolderKind folder, CatalogActionKind action) =>
        "catalog." + string.Concat(folder.ToString().Select((c, i) => char.IsUpper(c) ? (i > 0 ? "_" : string.Empty) + char.ToLowerInvariant(c) : c.ToString()))
        + "." + action.ToString().ToLowerInvariant();

    private static async Task<Result<CatalogItem>> FindAsync(
        SessionHandle handle, ICatalogProvider catalog, CatalogFolderKind folder, string itemKey, CancellationToken cancellationToken)
    {
        var listing = await catalog.ListAsync(handle.Session, folder, cancellationToken);
        if (listing.IsFailure)
        {
            return listing.IsCancelled ? Result<CatalogItem>.Cancelled() : listing.Error!;
        }

        var item = listing.Value.Items.FirstOrDefault(i => i.Key == itemKey);
        return item is null ? Error.NotFound("catalog.item_not_found", "The object no longer exists.") : item;
    }

    private async Task<Result<T>> WithSessionAsync<T>(
        Guid sessionId,
        CatalogFolderKind folder,
        CancellationToken cancellationToken,
        Func<SessionHandle, ICatalogProvider, CancellationToken, Task<Result<T>>> read)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.Catalog is not { } catalog || !catalog.Folders.Any(f => f.Kind == folder))
        {
            return Unsupported;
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
                return await read(handle, catalog, linked.Token);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<T>.Cancelled();
            }
        }
    }

    private Task<Result<(SessionHandle Handle, CatalogScript Script, RiskAssessment Assessment)>> PrepareAsync(
        CatalogActionRequest request, CancellationToken cancellationToken) =>
        WithSessionAsync<(SessionHandle, CatalogScript, RiskAssessment)>(request.SessionId, request.Folder, cancellationToken, async (handle, catalog, token) =>
        {
            var action = catalog.Folders.First(f => f.Kind == request.Folder).Actions.FirstOrDefault(a => a.Kind == request.Action);
            if (action is null)
            {
                return Error.Unsupported("catalog.action_unsupported", "This action is not available here.");
            }

            CatalogItem? item = null;
            if (action.OnItem)
            {
                var found = await FindAsync(handle, catalog, request.Folder, request.ItemKey ?? string.Empty, token);
                if (found.IsFailure)
                {
                    return found.IsCancelled ? Result<(SessionHandle, CatalogScript, RiskAssessment)>.Cancelled() : found.Error!;
                }

                item = found.Value;
            }

            var built = catalog.BuildAction(request.Folder, request.Action, item, request.Values);
            if (built.IsFailure)
            {
                return built.Error!;
            }

            var script = built.Value;
            if (!action.CopyOnly && classifier.Classify(handle.Context.DialectKey, script.Text) == StatementIntent.Read)
            {
                return Error.Validation("catalog.script_inconsistent", "The generated script is not a change; it was not run.");
            }

            var assessment = evaluator.Evaluate(new RiskRequest(
                StatementIntent.Administrative,
                new SqlRiskFacts(script.Destructive ? StatementRisk.Destructive : StatementRisk.None, script.Target),
                handle.Context.Environment,
                handle.Context.ReadOnly));
            return (handle, script, assessment);
        });
}
