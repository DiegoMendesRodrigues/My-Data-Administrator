using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Schema;

/// <summary>
/// Reads the structure of the session's database through the connector's <c>ISchemaReader</c> (RF-MDA-040,
/// ADR-MDA-025). It only reads the catalogs; it honours the capability and the session lifetime and, like an
/// export, has no default timeout (a large catalog can take a while): the user's cancel or closing the
/// session stops it.
/// </summary>
internal sealed class ReadSchemaUseCase(ISessionManager sessions) : IReadSchemaUseCase
{
    public async Task<Result<SchemaSnapshot>> ExecuteAsync(Guid sessionId, string? schema, CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!handle.Capabilities.GetState(CapabilityKeys.SchemaRead).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.SchemaRead);
        }

        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                return await handle.Connector.SchemaReader.ReadAsync(handle.Session, string.IsNullOrWhiteSpace(schema) ? null : schema, linked.Token);
            }
            catch (OperationCanceledException)
            {
                return Result<SchemaSnapshot>.Cancelled();
            }
        }
    }
}
