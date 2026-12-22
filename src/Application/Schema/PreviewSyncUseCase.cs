using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Schema;

/// <summary>
/// Shows what a synchronization would run and the confirmation to run it (RF-MDA-043, ADR-MDA-026). It reads the structure of
/// the database but changes nothing and audits nothing; on a read-only connection, or with a step the dialect cannot do, it says
/// so and issues no token.
/// </summary>
internal sealed class PreviewSyncUseCase(
    ISessionManager sessions,
    ISchemaPlanner planner,
    IStatementClassifier classifier,
    IStatementSplitter splitter,
    ISqlDialectRegistry dialects,
    IStatementRiskAnalyzer analyzer,
    IRiskEvaluator evaluator,
    IConfirmationTokens confirmationTokens) : IPreviewSyncUseCase
{
    public async Task<Result<SyncPreviewDto>> ExecuteAsync(SyncRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        var prepared = await SyncSupport.PrepareAsync(handle, request, planner, classifier, splitter, dialects, analyzer, evaluator, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.IsCancelled ? Result<SyncPreviewDto>.Cancelled() : prepared.Error!;
        }

        var sync = prepared.Value;
        var production = handle.Context.Environment == EnvironmentKind.Production;
        if (sync.Blocked is not null || sync.Plan.Script.Statements.Count == 0)
        {
            return new SyncPreviewDto(sync.Plan, sync.Destructive, production, sync.Transactional, sync.Blocked, null);
        }

        var ticket = confirmationTokens.Issue(request.SessionId, sync.Hash);
        var confirmation = new ConfirmationRequestDto(
            ticket.Token, sync.Assessment.Target ?? string.Empty, StatementIntent.SchemaChange.ToString(), sync.Destructive, production, ticket.ExpiresAtUtc);
        return new SyncPreviewDto(sync.Plan, sync.Destructive, production, sync.Transactional, null, confirmation);
    }
}
