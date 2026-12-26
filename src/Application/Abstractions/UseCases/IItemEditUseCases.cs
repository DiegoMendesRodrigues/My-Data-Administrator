using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.ItemEditing;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Reads a document to edit it (ADR-MDA-080).</summary>
public interface IOpenDocumentUseCase
{
    /// <summary>Reads the document with the id a browsed row carries.</summary>
    Task<Result<DocumentSnapshot>> ExecuteAsync(Guid sessionId, string objectId, string documentId, CancellationToken cancellationToken);
}

/// <summary>Says what a document change will do and asks for confirmation; writes nothing.</summary>
public interface IPreviewDocumentChangeUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<DocumentPreviewDto>> ExecuteAsync(DocumentChangeRequest request, CancellationToken cancellationToken);
}

/// <summary>Writes a confirmed document change once.</summary>
public interface IApplyDocumentChangeUseCase
{
    /// <summary>Executes the use case. Cancelling is honoured only before the change is sent.</summary>
    Task<Result<Unit>> ExecuteAsync(DocumentChangeRequest request, CancellationToken cancellationToken);
}

/// <summary>Reads a key to edit it (ADR-MDA-081).</summary>
public interface IOpenKeyUseCase
{
    /// <summary>Reads the key.</summary>
    Task<Result<KeySnapshot>> ExecuteAsync(
        Guid sessionId, int database, byte[] key, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);
}

/// <summary>Says what a key change will do and asks for confirmation; writes nothing.</summary>
public interface IPreviewKeyChangeUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<KeyPreviewDto>> ExecuteAsync(KeyChangeRequest request, CancellationToken cancellationToken);
}

/// <summary>Writes a confirmed key change once.</summary>
public interface IApplyKeyChangeUseCase
{
    /// <summary>Executes the use case. Cancelling is honoured only before the change is sent.</summary>
    Task<Result<Unit>> ExecuteAsync(KeyChangeRequest request, CancellationToken cancellationToken);
}
