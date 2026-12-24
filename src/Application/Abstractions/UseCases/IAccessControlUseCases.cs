using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Users, roles and privileges of an open session (ADR-MDA-069). Read only in this phase.</summary>
public interface IAccessControlUseCases
{
    /// <summary>Every user and role, by name.</summary>
    Task<Result<IReadOnlyList<PrincipalDto>>> ListPrincipalsAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Attributes, memberships and grants of one user or role.</summary>
    Task<Result<PrincipalDetailsDto>> GetPrincipalAsync(Guid sessionId, string name, CancellationToken cancellationToken);
}
