using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Costly statements, plans and index findings (RF-MDA-052, ADR-MDA-044). Nothing here runs a user's statement.</summary>
public interface IQueryAnalysisUseCases
{
    /// <summary>The statements that cost the most; fails with the server's message when its statistics are off.</summary>
    Task<Result<TopQueriesDto>> ListTopQueriesAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>The plan of one statement, without running it; more than one statement is refused.</summary>
    Task<Result<PlanDto>> ExplainAsync(ExplainRequest request, CancellationToken cancellationToken);

    /// <summary>The same plan as a tree, for the connectors that offer it (<c>IDatabaseConnector.Plans</c>).</summary>
    Task<Result<PlanTreeDto>> ExplainTreeAsync(ExplainRequest request, CancellationToken cancellationToken);

    /// <summary>Unused and missing indexes, only where the server gives the evidence; unsupported elsewhere.</summary>
    Task<Result<IndexFindingsDto>> ListIndexFindingsAsync(Guid sessionId, CancellationToken cancellationToken);
}
