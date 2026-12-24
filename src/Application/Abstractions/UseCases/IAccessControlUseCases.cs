using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Users, roles and privileges of an open session (ADR-MDA-069).</summary>
public interface IAccessControlUseCases
{
    /// <summary>What the server's dialect lets the screen edit.</summary>
    Task<Result<AccessFeatures>> GetFeaturesAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Every user and role, by name.</summary>
    Task<Result<IReadOnlyList<PrincipalDto>>> ListPrincipalsAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Attributes, memberships and grants of one user or role.</summary>
    Task<Result<PrincipalDetailsDto>> GetPrincipalAsync(Guid sessionId, string name, string? scope, CancellationToken cancellationToken);

    /// <summary>The commands of the changes, with passwords masked, the warnings and the token to apply them.</summary>
    Task<Result<AccessPreviewDto>> PreviewAsync(Guid sessionId, IReadOnlyList<AccessChange> changes, CancellationToken cancellationToken);

    /// <summary>Runs the changes that were previewed.</summary>
    Task<Result<AccessApplyResultDto>> ApplyAsync(
        Guid sessionId, IReadOnlyList<AccessChange> changes, string confirmationToken, CancellationToken cancellationToken);
}
