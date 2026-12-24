using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Application.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Access;

/// <summary>
/// Reads the server's catalog about users, roles and privileges (ADR-MDA-069). The reads never touch the SQL history, and the
/// application never computes an effective privilege: it shows what was granted and to whom.
/// </summary>
internal sealed class AccessControlUseCases(ISessionManager sessions, TimeProvider timeProvider) : IAccessControlUseCases
{
    internal const int MaxPrivileges = IAccessControlProvider.MaxPrivileges;

    private static readonly Error NotSupported = Error.Unsupported("access.unsupported", "This connector does not show users and roles.");

    public Task<Result<IReadOnlyList<PrincipalDto>>> ListPrincipalsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        WithSessionAsync<IReadOnlyList<PrincipalDto>>(sessionId, async (handle, provider, token) =>
        {
            var rows = await MonitoringUseCases.ReadRowsAsync(handle, provider.BuildPrincipalsCommand(), token);
            return rows.IsFailure
                ? rows.IsCancelled ? Result<IReadOnlyList<PrincipalDto>>.Cancelled() : rows.Error!
                : rows.Value.Select(Principal).ToArray();
        }, cancellationToken);

    public Task<Result<PrincipalDetailsDto>> GetPrincipalAsync(Guid sessionId, string name, CancellationToken cancellationToken) =>
        WithSessionAsync<PrincipalDetailsDto>(sessionId, async (handle, provider, token) =>
        {
            var principals = await MonitoringUseCases.ReadRowsAsync(handle, provider.BuildPrincipalsCommand(), token);
            if (principals.IsFailure)
            {
                return principals.IsCancelled ? Result<PrincipalDetailsDto>.Cancelled() : principals.Error!;
            }

            var principal = principals.Value.Select(Principal).FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
            if (principal is null)
            {
                return Error.Validation("access.not_found", "The server no longer has this user or role.");
            }

            var memberships = await MonitoringUseCases.ReadRowsAsync(handle, provider.BuildMembershipsCommand(), token);
            if (memberships.IsFailure)
            {
                return memberships.IsCancelled ? Result<PrincipalDetailsDto>.Cancelled() : memberships.Error!;
            }

            var grants = await MonitoringUseCases.ReadRowsAsync(handle, provider.BuildPrivilegesCommand(name), token);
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

            var memberOf = memberships.Value.Where(m => MonitoringUseCases.Text(m, "member_name") == name)
                .Select(m => new MembershipDto(MonitoringUseCases.Text(m, "role_name") ?? string.Empty, MonitoringUseCases.Number(m, "admin_option") == 1));
            var members = memberships.Value.Where(m => MonitoringUseCases.Text(m, "role_name") == name)
                .Select(m => new MembershipDto(MonitoringUseCases.Text(m, "member_name") ?? string.Empty, MonitoringUseCases.Number(m, "admin_option") == 1));
            return new PrincipalDetailsDto(principal, memberOf.ToArray(), members.ToArray(), privileges, truncated, timeProvider.GetUtcNow());
        }, cancellationToken);

    private static PrincipalDto Principal(Dictionary<string, object?> row) => new(
        MonitoringUseCases.Text(row, "name") ?? string.Empty,
        Flag(row, "can_login"), Flag(row, "superuser"), Flag(row, "create_db"), Flag(row, "create_role"), Flag(row, "replication"),
        Flag(row, "inherit"), MonitoringUseCases.Number(row, "connection_limit"), MonitoringUseCases.Text(row, "valid_until"),
        Flag(row, "is_current"), Flag(row, "is_system"));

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
