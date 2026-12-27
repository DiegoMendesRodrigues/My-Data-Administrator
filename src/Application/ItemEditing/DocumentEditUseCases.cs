using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.ItemEditing;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;

namespace MyDataAdministrator.Application.ItemEditing;

/// <summary>Shared parts of the document use cases (ADR-MDA-080).</summary>
internal static class DocumentWrites
{
    /// <summary>Operation name of the audit trail.</summary>
    public const string Operation = "data.document_edit";

    public static Error NotAvailable { get; } = ApplicationErrors.CapabilityUnsupported(CapabilityKeys.DocumentEdit);

    public static ItemWrite Of(DocumentChangeRequest request)
    {
        // Canonical and length-prefixed: two different changes never give the same hash.
        var text = new StringBuilder();
        void Add(string? value) => text.Append(value is null ? "~" : value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value).Append('|');
        Add(request.ObjectId);
        Add(request.Change.Kind.ToString());
        Add(request.Change.Original);
        Add(request.Change.Edited);
        var parts = request.ObjectId.Split('/');
        var collection = parts.Length > 1 ? string.Join('.', parts[1..].Select(Uri.UnescapeDataString)) : request.ObjectId;
        var operation = request.Change.Kind switch
        {
            DocumentChangeKind.CreateCollection => "data.collection_create",
            DocumentChangeKind.DropCollection => "data.collection_drop",
            _ => Operation,
        };
        if (request.Change.Kind == DocumentChangeKind.CreateCollection)
        {
            collection += "." + request.Change.Edited;
        }

        return new ItemWrite(
            request.SessionId, CapabilityKeys.DocumentEdit, operation, $"{collection} ({request.Change.Kind})",
            TextHash.Sha256(text.ToString()), request.Change.Kind is DocumentChangeKind.Delete or DocumentChangeKind.DropCollection);
    }
}

internal sealed class OpenDocumentUseCase(ISessionManager sessions, QueryExecutionLimits limits, TimeProvider timeProvider) : IOpenDocumentUseCase
{
    public async Task<Result<DocumentSnapshot>> ExecuteAsync(
        Guid sessionId, string objectId, string documentId, CancellationToken cancellationToken)
    {
        var session = ItemWriteGate.Session(sessions, sessionId, CapabilityKeys.DocumentEdit);
        if (session.IsFailure)
        {
            return session.Error!;
        }

        var handle = session.Value;
        if (handle.Connector.DocumentEditor is not { } editor)
        {
            return DocumentWrites.NotAvailable;
        }

        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            using var closing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(limits.DefaultCommandTimeoutSeconds), timeProvider);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(closing.Token, timeout.Token);
            try
            {
                return await editor.ReadAsync(handle.Session, objectId, documentId, linked.Token);
            }
            catch (OperationCanceledException) when (closing.IsCancellationRequested)
            {
                return Result<DocumentSnapshot>.Cancelled();
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                return ApplicationErrors.QueryTimeout;
            }
        }
    }
}

internal sealed class PreviewDocumentChangeUseCase(
    ISessionManager sessions, IRiskEvaluator riskEvaluator, IConfirmationTokens confirmationTokens, AuditRecorder auditRecorder)
    : IPreviewDocumentChangeUseCase
{
    public async Task<Result<DocumentPreviewDto>> ExecuteAsync(DocumentChangeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var write = DocumentWrites.Of(request);
        var session = ItemWriteGate.Session(sessions, request.SessionId, write.Capability);
        if (session.IsFailure)
        {
            return session.Error!;
        }

        var handle = session.Value;
        if (handle.Connector.DocumentEditor is not { } editor)
        {
            return DocumentWrites.NotAvailable;
        }

        var assessed = await ItemWriteGate.AssessAsync(handle, write, riskEvaluator, auditRecorder);
        if (assessed.IsFailure)
        {
            return assessed.Error!;
        }

        var fields = editor.Compare(request.Change);
        if (fields.IsFailure)
        {
            return fields.Error!;
        }

        return new DocumentPreviewDto(
            fields.Value, write.Destructive, ItemWriteGate.Confirmation(handle, write, assessed.Value, confirmationTokens));
    }
}

internal sealed class ApplyDocumentChangeUseCase(
    ISessionManager sessions,
    IRiskEvaluator riskEvaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits,
    TimeProvider timeProvider) : IApplyDocumentChangeUseCase
{
    public Task<Result<Unit>> ExecuteAsync(DocumentChangeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ItemWriteGate.ApplyAsync(
            sessions, riskEvaluator, confirmationTokens, auditRecorder, limits, timeProvider, DocumentWrites.Of(request),
            request.ConfirmationToken,
            (handle, token) => handle.Connector.DocumentEditor is { } editor
                ? editor.ApplyAsync(handle.Session, request.ObjectId, request.Change, token)
                : Task.FromResult<Result<Unit>>(DocumentWrites.NotAvailable),
            cancellationToken);
    }
}
