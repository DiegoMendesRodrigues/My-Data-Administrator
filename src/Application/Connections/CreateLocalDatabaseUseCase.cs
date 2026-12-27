using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Connections;

/// <summary>
/// Never overwrites: the final name is reserved first, the database is written beside it and takes its place at the end.
/// The audit keeps that a database was created, never where (ADR-MDA-092).
/// </summary>
internal sealed class CreateLocalDatabaseUseCase(IConnectorRegistry connectors, AuditRecorder audit) : ICreateLocalDatabaseUseCase
{
    private const string Operation = "database.create";

    public string? ExtensionOf(string connectorId) => Creator(connectorId)?.Extension;

    public async Task<Result<Unit>> ExecuteAsync(string connectorId, string path, CancellationToken cancellationToken)
    {
        if (Creator(connectorId) is not { } creator)
        {
            return ApplicationErrors.CapabilityUnsupported("database.create");
        }

        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            return Error.Validation("database.path_invalid", "The full path of the new file is required.");
        }

        try
        {
            using (new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            {
            }
        }
        catch (IOException) when (File.Exists(path) || Directory.Exists(path))
        {
            return Error.Conflict("database.file_exists", "There is already a file with this name; nothing was changed.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return await DoneAsync(Error.Conflict("database.create_failed", ex.Message));
        }

        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var created = false;
        try
        {
            var result = await creator.CreateAsync(temporary, cancellationToken);
            if (result.IsFailure)
            {
                return await DoneAsync(result.Error);
            }

            File.Move(temporary, path, overwrite: true);
            created = true;
            await audit.RecordRemoteAsync(Operation, AuditOutcome.Succeeded, null, "local");
            return Unit.Value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return await DoneAsync(Error.Conflict("database.create_failed", ex.Message));
        }
        finally
        {
            Discard(temporary);
            if (!created)
            {
                Discard(path);
            }
        }
    }

    private async Task<Result<Unit>> DoneAsync(Error error)
    {
        await audit.RecordRemoteAsync(Operation, AuditOutcome.Failed, error.Code, "local");
        return error;
    }

    private static void Discard(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover of a failure; the failure itself is what gets reported.
        }
    }

    private ILocalDatabaseCreator? Creator(string connectorId) =>
        connectors.TryGet(new ConnectorId(connectorId), out var connector) ? connector.FileCreator : null;
}
