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

/// <summary>Shared parts of the key use cases (ADR-MDA-081).</summary>
internal static class KeyWrites
{
    /// <summary>Operation name of the audit trail.</summary>
    public const string Operation = "data.key_edit";

    /// <summary>Largest value or member written, and the largest one read for editing.</summary>
    public const int MaxValueBytes = 1024 * 1024;

    /// <summary>Above this length only the first and the last item of a list can be changed.</summary>
    public const long MaxListPositionEdit = 100_000;

    public static Error NotAvailable { get; } = ApplicationErrors.CapabilityUnsupported(CapabilityKeys.KeyEdit);

    public static Error Invalid { get; } = Error.Validation("edit.request_invalid", "The change of the key is not complete or not valid.");

    public static Error TooLarge { get; } = Error.Validation("edit.value_too_large", "A value is above the limit of 1 MiB.");

    /// <summary>Checks that the change has what its kind needs; the connector checks the server.</summary>
    public static Error? Validate(KeyChange change)
    {
        if (change.Key is null || change.Database is < 0 or > 255)
        {
            return Invalid;
        }

        if (new[] { change.Field, change.OldValue, change.NewValue, change.Previous, change.Next }.Any(v => v?.Length > MaxValueBytes))
        {
            return TooLarge;
        }

        if (change.TtlSeconds is <= 0 || change.NewScore is { } score && !double.IsFinite(score))
        {
            return Invalid;
        }

        var listAt = change is { Index: >= 0, Length: > 0, OldValue: not null } && change.Index < change.Length
            && (change.Index == 0 || change.Previous is not null) && (change.Index == change.Length - 1 || change.Next is not null);
        var complete = change.Kind switch
        {
            KeyChangeKind.SetText => change.Type == KeyKind.String && change.OldValue is not null && change.NewValue is not null,
            KeyChangeKind.HashAdd => change.Type == KeyKind.Hash && change.Field is not null && change.NewValue is not null,
            KeyChangeKind.HashSet => change.Type == KeyKind.Hash && change.Field is not null && change.OldValue is not null && change.NewValue is not null,
            KeyChangeKind.HashRemove => change.Type == KeyKind.Hash && change.Field is not null && change.OldValue is not null,
            KeyChangeKind.ListPushHead or KeyChangeKind.ListPushTail => change.Type == KeyKind.List && change.NewValue is not null,
            KeyChangeKind.ListSet => change.Type == KeyKind.List && listAt && change.NewValue is not null && EditablePosition(change),
            KeyChangeKind.ListRemove => change.Type == KeyKind.List && listAt && EditablePosition(change),
            KeyChangeKind.SetAdd => change.Type == KeyKind.Set && change.NewValue is not null,
            KeyChangeKind.SetRemove => change.Type == KeyKind.Set && change.OldValue is not null,
            KeyChangeKind.SortedSetAdd => change.Type == KeyKind.SortedSet && change.NewValue is not null && change.NewScore is not null,
            KeyChangeKind.SortedSetScore => change.Type == KeyKind.SortedSet && change.OldValue is not null && change.OldScore is not null && change.NewScore is not null,
            KeyChangeKind.SortedSetRemove => change.Type == KeyKind.SortedSet && change.OldValue is not null && change.OldScore is not null,
            KeyChangeKind.Create => change.Key.Length is > 0 and <= MaxValueBytes && change.NewValue is not null && change.Type switch
            {
                KeyKind.String or KeyKind.List or KeyKind.Set => true,
                KeyKind.Hash => change.Field is not null,
                KeyKind.SortedSet => change.NewScore is not null,
                _ => false,
            },
            KeyChangeKind.DeleteKey or KeyChangeKind.RemoveExpiry => true,
            KeyChangeKind.SetExpiry => change.TtlSeconds is > 0,
            KeyChangeKind.StreamAdd => change.Type == KeyKind.Stream && change.NewValue is not null,
            KeyChangeKind.StreamRemove => change.Type == KeyKind.Stream && change.Field is not null,
            KeyChangeKind.StreamTrim => change.Type == KeyKind.Stream && change.Keep is >= 0,
            KeyChangeKind.GroupCreate => change.Type == KeyKind.Stream && change.Field is { Length: > 0 },
            KeyChangeKind.GroupRemove => change.Type == KeyKind.Stream && change.Field is { Length: > 0 },
            KeyChangeKind.Rename => change.NewValue is { Length: > 0 } && !change.NewValue.AsSpan().SequenceEqual(change.Key),
            _ => false,
        };
        return complete ? null : Invalid;
    }

    /// <summary>A very long list is only changed at its ends (ADR-MDA-081).</summary>
    public static bool EditablePosition(KeyChange change) =>
        change.Length <= MaxListPositionEdit || change.Index == 0 || change.Index == change.Length - 1;

    public static bool IsDestructive(KeyChange change) => change.Kind is KeyChangeKind.HashRemove or KeyChangeKind.ListRemove
        or KeyChangeKind.SetRemove or KeyChangeKind.SortedSetRemove or KeyChangeKind.DeleteKey or KeyChangeKind.SetExpiry
        or KeyChangeKind.StreamRemove or KeyChangeKind.StreamTrim or KeyChangeKind.GroupRemove;

    public static ItemWrite Of(KeyChangeRequest request)
    {
        var change = request.Change;
        var text = new StringBuilder();
        void Add(string? value) => text.Append(value is null ? "~" : value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value).Append('|');
        void Bytes(byte[]? value) => Add(value is null ? null : Convert.ToBase64String(value));
        Add(change.Database.ToString(CultureInfo.InvariantCulture));
        Bytes(change.Key);
        Add(change.Type.ToString());
        Add(change.Kind.ToString());
        Bytes(change.Field);
        Bytes(change.OldValue);
        Bytes(change.NewValue);
        Add(change.OldScore?.ToString("R", CultureInfo.InvariantCulture));
        Add(change.NewScore?.ToString("R", CultureInfo.InvariantCulture));
        Add(change.Index?.ToString(CultureInfo.InvariantCulture));
        Add(change.Length?.ToString(CultureInfo.InvariantCulture));
        Bytes(change.Previous);
        Bytes(change.Next);
        Add(change.TtlSeconds?.ToString(CultureInfo.InvariantCulture));
        Add(change.Keep?.ToString(CultureInfo.InvariantCulture));

        // The name of the key stays out of the record: it often carries identifiers of people.
        return new ItemWrite(
            request.SessionId, CapabilityKeys.KeyEdit, Operation,
            string.Create(CultureInfo.InvariantCulture, $"db{change.Database} ({change.Type} {change.Kind})"),
            TextHash.Sha256(text.ToString()), IsDestructive(change));
    }
}

internal sealed class OpenKeyUseCase(ISessionManager sessions, QueryExecutionLimits limits, TimeProvider timeProvider) : IOpenKeyUseCase
{
    public async Task<Result<KeySnapshot>> ExecuteAsync(
        Guid sessionId, int database, byte[] key, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var session = ItemWriteGate.Session(sessions, sessionId, CapabilityKeys.KeyEdit);
        if (session.IsFailure)
        {
            return session.Error!;
        }

        var handle = session.Value;
        if (handle.Connector.KeyValueEditor is not { } editor)
        {
            return KeyWrites.NotAvailable;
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
                return await editor.ReadAsync(handle.Session, database, key, progress, linked.Token);
            }
            catch (OperationCanceledException) when (closing.IsCancellationRequested)
            {
                return Result<KeySnapshot>.Cancelled();
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                return ApplicationErrors.QueryTimeout;
            }
        }
    }
}

internal sealed class PreviewKeyChangeUseCase(
    ISessionManager sessions, IRiskEvaluator riskEvaluator, IConfirmationTokens confirmationTokens, AuditRecorder auditRecorder)
    : IPreviewKeyChangeUseCase
{
    public async Task<Result<KeyPreviewDto>> ExecuteAsync(KeyChangeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (KeyWrites.Validate(request.Change) is { } invalid)
        {
            return invalid;
        }

        var write = KeyWrites.Of(request);
        var session = ItemWriteGate.Session(sessions, request.SessionId, write.Capability);
        if (session.IsFailure)
        {
            return session.Error!;
        }

        var handle = session.Value;
        if (handle.Connector.KeyValueEditor is null)
        {
            return KeyWrites.NotAvailable;
        }

        var assessed = await ItemWriteGate.AssessAsync(handle, write, riskEvaluator, auditRecorder);
        if (assessed.IsFailure)
        {
            return assessed.Error!;
        }

        var change = request.Change;
        var disappears = change.Kind == KeyChangeKind.DeleteKey
            || (change.Kind is KeyChangeKind.HashRemove or KeyChangeKind.ListRemove or KeyChangeKind.SetRemove or KeyChangeKind.SortedSetRemove
                && change.Length == 1);
        return new KeyPreviewDto(
            write.Destructive, disappears, ItemWriteGate.Confirmation(handle, write, assessed.Value, confirmationTokens));
    }
}

internal sealed class ApplyKeyChangeUseCase(
    ISessionManager sessions,
    IRiskEvaluator riskEvaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits,
    TimeProvider timeProvider) : IApplyKeyChangeUseCase
{
    public async Task<Result<Unit>> ExecuteAsync(KeyChangeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (KeyWrites.Validate(request.Change) is { } invalid)
        {
            return invalid;
        }

        return await ItemWriteGate.ApplyAsync(
            sessions, riskEvaluator, confirmationTokens, auditRecorder, limits, timeProvider, KeyWrites.Of(request),
            request.ConfirmationToken,
            (handle, token) => handle.Connector.KeyValueEditor is { } editor
                ? editor.ApplyAsync(handle.Session, request.Change, token)
                : Task.FromResult<Result<Unit>>(KeyWrites.NotAvailable),
            cancellationToken);
    }
}
