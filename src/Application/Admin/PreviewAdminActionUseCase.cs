using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Admin;

/// <summary>
/// Shows the exact script of an administrative action and the confirmation to run it (RF-MDA-014, CA-MDA-007, ADR-MDA-020).
/// Runs nothing and audits nothing; on a read-only connection it says so and issues no token.
/// </summary>
internal sealed class PreviewAdminActionUseCase(
    ISessionManager sessions,
    IStatementClassifier classifier,
    IStatementRiskAnalyzer analyzer,
    IRiskEvaluator evaluator,
    IConfirmationTokens confirmationTokens) : IPreviewAdminActionUseCase
{
    public async Task<Result<AdminPreviewDto>> ExecuteAsync(AdminActionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        var prepared = await AdminSupport.PrepareAsync(handle, request, classifier, analyzer, evaluator, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.IsCancelled ? Result<AdminPreviewDto>.Cancelled() : prepared.Error!;
        }

        var (script, assessment, destructive) = prepared.Value;
        var production = handle.Context.Environment == EnvironmentKind.Production;
        if (assessment.Decision == RiskDecision.Block || handle.Context.ReadOnly)
        {
            return new AdminPreviewDto(script.Text, script.Target, destructive, production, true, script.Notes, null);
        }

        var ticket = confirmationTokens.Issue(request.SessionId, AdminSupport.HashOf(script.Text));
        var confirmation = new ConfirmationRequestDto(ticket.Token, script.Target, StatementIntent.SchemaChange.ToString(), destructive, production, ticket.ExpiresAtUtc);
        return new AdminPreviewDto(script.Text, script.Target, destructive, production, false, script.Notes, confirmation);
    }
}
