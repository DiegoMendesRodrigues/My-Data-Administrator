using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Opens a session for a saved profile.</summary>
public interface IOpenSessionUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<SessionDescriptor>> ExecuteAsync(Guid connectionId, CancellationToken cancellationToken) =>
        ExecuteAsync(connectionId, null, cancellationToken);

    /// <summary>Opens the session in another database of the same server (ADR-MDA-072); null is the connection's own.</summary>
    Task<Result<SessionDescriptor>> ExecuteAsync(Guid connectionId, string? database, CancellationToken cancellationToken);
}

/// <summary>Closes an open session.</summary>
public interface ICloseSessionUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<Unit>> ExecuteAsync(Guid sessionId, CancellationToken cancellationToken);
}

/// <summary>Executes a command on an open session (DADS §12.2).</summary>
public interface IExecuteQueryUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<QueryExecutionSummaryDto>> ExecuteAsync(
        QueryExecutionRequest request,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken);
}

/// <summary>Lists metadata objects of an open session.</summary>
public interface IListMetadataUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<IReadOnlyList<DatabaseObject>>> ExecuteAsync(
        Guid sessionId,
        MetadataQuery query,
        CancellationToken cancellationToken);
}

/// <summary>Gets the DDL of a metadata object of an open session (RF-MDA-011).</summary>
public interface IGetCreateScriptUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<string>> ExecuteAsync(Guid sessionId, string objectId, CancellationToken cancellationToken);

    /// <summary>The script that replaces the object, to be edited and run by the user (ADR-MDA-093). Runs nothing.</summary>
    Task<Result<string>> ExecuteForEditAsync(Guid sessionId, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(Error.Unsupported("admin.edit_unsupported", "The definition of this object cannot be edited here."));
}
