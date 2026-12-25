using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Connections;

/// <summary>
/// Replaces only the saved password of a profile, after the password of its own user was changed on the server
/// (ADR-MDA-069). Nothing else of the profile is touched; the new secret is stored before the old one is deleted.
/// </summary>
internal sealed partial class UpdateConnectionPasswordUseCase(
    IConnectionProfileRepository profiles,
    ISecretStore secrets,
    TimeProvider timeProvider,
    ILogger<UpdateConnectionPasswordUseCase> logger) : IUpdateConnectionPasswordUseCase
{
    public async Task<Result<Unit>> ExecuteAsync(Guid connectionId, string? userName, string password, CancellationToken cancellationToken)
    {
        if (connectionId == Guid.Empty)
        {
            return ApplicationErrors.InvalidIdentifier("connection");
        }

        if (string.IsNullOrEmpty(password))
        {
            return ApplicationErrors.SecretRequired;
        }

        var found = await profiles.GetAsync(new ConnectionId(connectionId), cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        // The profile may have been edited after the session opened: the password belongs to that user only.
        var profile = found.Value;
        if (profile.Authentication != AuthenticationKind.UsernamePassword || profile.UserName != userName)
        {
            return Error.Conflict("connection.password_other_user", "The saved connection now signs in as another user.");
        }

        var oldSecret = profile.Secret;
        var stored = await secrets.StoreAsync(password.AsMemory(), cancellationToken);
        if (stored.IsFailure)
        {
            return stored.Error;
        }

        profile.ReplaceSecret(stored.Value, timeProvider.GetUtcNow());
        var saved = await profiles.UpdateAsync(profile, cancellationToken);
        if (saved.IsFailure)
        {
            await DeleteAsync(stored.Value, profile.Id).ConfigureAwait(false);
            return saved.Error;
        }

        if (oldSecret is not null)
        {
            await DeleteAsync(oldSecret, profile.Id).ConfigureAwait(false);
        }

        LogUpdated(logger, profile.Id);
        return Unit.Value;
    }

    private async Task DeleteAsync(SecretReference secret, ConnectionId id)
    {
        // Cleanup runs even if the caller cancelled.
        var deleted = await secrets.DeleteAsync(secret, CancellationToken.None).ConfigureAwait(false);
        if (deleted.IsFailure)
        {
            LogOrphanSecret(logger, id, deleted.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Saved password of connection profile {ConnectionId} replaced")]
    private static partial void LogUpdated(ILogger logger, ConnectionId connectionId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove an unused secret of connection profile {ConnectionId} ({ErrorCode})")]
    private static partial void LogOrphanSecret(ILogger logger, ConnectionId connectionId, string errorCode);
}
