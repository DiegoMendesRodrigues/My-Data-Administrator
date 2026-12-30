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
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.ItemEditing;

/// <summary>Shared parts of the container use cases (ADR-MDA-096).</summary>
internal static class ContainerWrites
{
    public static Error NotAvailable(ContainerActionKind kind) =>
        ApplicationErrors.CapabilityUnsupported(ContainerActions.CapabilityOf(kind));

    public static ItemWrite Of(ContainerActionRequest request)
    {
        var action = request.Action;
        var parts = action.ObjectId.Split('/');
        var target = parts.Length > 1 ? string.Join('.', parts[1..].Select(Uri.UnescapeDataString)) : action.ObjectId;
        if (action.Name is { } name)
        {
            target = target.Length == 0 ? name : $"{target} → {name}";
        }

        return new ItemWrite(
            request.SessionId,
            ContainerActions.CapabilityOf(action.Kind),
            ContainerActions.OperationOf(action.Kind),
            $"{target} ({action.Kind})",
            ItemWriteGate.Hash(action.ObjectId, action.Kind.ToString(), action.Name, action.Definition),
            ContainerActions.IsDestructive(action.Kind));
    }

    public static IContainerAdminProvider? ProviderOf(IDatabaseConnector connector, ContainerActionKind kind) =>
        connector.ContainerAdmin is { } admin && admin.Actions.Contains(kind) ? admin : null;
}

internal sealed class ItemWriteSupportUseCase(ISessionManager sessions) : IItemWriteSupportUseCase
{
    public ItemWriteSupportDto Execute(Guid sessionId)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle) || handle.Context.ReadOnly)
        {
            return ItemWriteSupportDto.None;
        }

        bool Usable(string capability) => handle.Capabilities.GetState(capability).IsUsable();
        var containers = handle.Connector.ContainerAdmin?.Actions
            .Where(k => Usable(ContainerActions.CapabilityOf(k)))
            .ToHashSet() ?? [];
        return new ItemWriteSupportDto(
            handle.Connector.DocumentEditor is not null && Usable(CapabilityKeys.DocumentEdit),
            handle.Connector.KeyValueEditor is not null && Usable(CapabilityKeys.KeyEdit),
            containers)
        {
            Targets = containers.ToDictionary(k => k, k => handle.Connector.ContainerAdmin!.TargetsOf(k)),
        };
    }
}

internal sealed class ReadContainerDefinitionUseCase(ISessionManager sessions, QueryExecutionLimits limits, TimeProvider timeProvider)
    : IReadContainerDefinitionUseCase
{
    public async Task<Result<string>> ExecuteAsync(Guid sessionId, ContainerAction action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        var session = ItemWriteGate.Session(sessions, sessionId, ContainerActions.CapabilityOf(action.Kind));
        if (session.IsFailure)
        {
            return session.Error!;
        }

        var handle = session.Value;
        if (ContainerWrites.ProviderOf(handle.Connector, action.Kind) is not { } admin)
        {
            return ContainerWrites.NotAvailable(action.Kind);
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
                return await admin.ReadDefinitionAsync(handle.Session, action, linked.Token);
            }
            catch (OperationCanceledException) when (closing.IsCancellationRequested)
            {
                return Result<string>.Cancelled();
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                return ApplicationErrors.QueryTimeout;
            }
        }
    }
}

internal sealed class PreviewContainerActionUseCase(
    ISessionManager sessions, IRiskEvaluator riskEvaluator, IConfirmationTokens confirmationTokens, AuditRecorder auditRecorder)
    : IPreviewContainerActionUseCase
{
    public async Task<Result<ContainerPreviewDto>> ExecuteAsync(ContainerActionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var write = ContainerWrites.Of(request);
        var session = ItemWriteGate.Session(sessions, request.SessionId, write.Capability);
        if (session.IsFailure)
        {
            return session.Error!;
        }

        var handle = session.Value;
        if (ContainerWrites.ProviderOf(handle.Connector, request.Action.Kind) is not { } admin)
        {
            return ContainerWrites.NotAvailable(request.Action.Kind);
        }

        var assessed = await ItemWriteGate.AssessAsync(handle, write, riskEvaluator, auditRecorder);
        if (assessed.IsFailure)
        {
            return assessed.Error!;
        }

        var plan = admin.Plan(request.Action);
        if (plan.IsFailure)
        {
            return plan.Error!;
        }

        return new ContainerPreviewDto(
            plan.Value, write.Destructive, ItemWriteGate.Confirmation(handle, write, assessed.Value, confirmationTokens));
    }
}

internal sealed class ApplyContainerActionUseCase(
    ISessionManager sessions,
    IRiskEvaluator riskEvaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits,
    TimeProvider timeProvider) : IApplyContainerActionUseCase
{
    public Task<Result<Unit>> ExecuteAsync(ContainerActionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var kind = request.Action.Kind;

        // No time limit, as in ADR-MDA-020: building an index on a large container takes longer than a command.
        return ItemWriteGate.ApplyAsync(
            sessions, riskEvaluator, confirmationTokens, auditRecorder, limits, timeProvider, ContainerWrites.Of(request),
            request.ConfirmationToken,
            (handle, token) => ContainerWrites.ProviderOf(handle.Connector, kind) is { } admin
                ? admin.ApplyAsync(handle.Session, request.Action, token)
                : Task.FromResult<Result<Unit>>(ContainerWrites.NotAvailable(kind)),
            cancellationToken,
            Timeout.InfiniteTimeSpan);
    }
}
