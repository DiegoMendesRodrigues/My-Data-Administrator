using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Application.Contracts.ItemEditing;

/// <summary>A change of one document on an open session.</summary>
/// <param name="SessionId">Open session.</param>
/// <param name="ObjectId">Collection.</param>
/// <param name="Change">The change.</param>
/// <param name="ConfirmationToken">Token the preview of this exact change gave.</param>
public sealed record DocumentChangeRequest(Guid SessionId, string ObjectId, DocumentChange Change, string? ConfirmationToken = null);

/// <summary>What a document change will do, before the user confirms.</summary>
/// <param name="Fields">Fields written or removed, with the value before and after.</param>
/// <param name="Destructive">Whether it removes a document.</param>
/// <param name="Confirmation">The question to answer; its token goes back with the same change.</param>
public sealed record DocumentPreviewDto(IReadOnlyList<DocumentFieldChange> Fields, bool Destructive, ConfirmationRequestDto Confirmation);

/// <summary>A change of one key on an open session.</summary>
/// <param name="SessionId">Open session.</param>
/// <param name="Change">The change.</param>
/// <param name="ConfirmationToken">Token the preview of this exact change gave.</param>
public sealed record KeyChangeRequest(Guid SessionId, KeyChange Change, string? ConfirmationToken = null);

/// <summary>What a key change will do, before the user confirms.</summary>
/// <param name="Destructive">Whether it removes something, or sets the key to expire.</param>
/// <param name="KeyDisappears">Whether the key ceases to exist (its last field, item or member is removed, or it is deleted).</param>
/// <param name="Confirmation">The question to answer; its token goes back with the same change.</param>
public sealed record KeyPreviewDto(bool Destructive, bool KeyDisappears, ConfirmationRequestDto Confirmation);

/// <summary>An action on a database, collection or index (ADR-MDA-096).</summary>
/// <param name="SessionId">Open session.</param>
/// <param name="Action">What to do.</param>
/// <param name="ConfirmationToken">Token of the preview, to apply it.</param>
public sealed record ContainerActionRequest(Guid SessionId, ContainerAction Action, string? ConfirmationToken = null);

/// <summary>What an action will send and the confirmation it waits for.</summary>
/// <param name="Plan">Command and warnings.</param>
/// <param name="Destructive">Whether it removes data or structure.</param>
/// <param name="Confirmation">Confirmation tied to the exact action.</param>
public sealed record ContainerPreviewDto(ContainerPlan Plan, bool Destructive, ConfirmationRequestDto Confirmation);

/// <summary>What the session can write in a non-relational database; all empty for a read-only profile.</summary>
/// <param name="Documents">Documents can be edited.</param>
/// <param name="Keys">Keys can be edited.</param>
/// <param name="Containers">Actions on databases, collections and indexes that are offered.</param>
public sealed record ItemWriteSupportDto(bool Documents, bool Keys, IReadOnlySet<ContainerActionKind> Containers)
{
    /// <summary>The kinds of object each action applies to; an action left out has the standard ones.</summary>
    public IReadOnlyDictionary<ContainerActionKind, IReadOnlyCollection<DatabaseObjectKind?>> Targets { get; init; } =
        new Dictionary<ContainerActionKind, IReadOnlyCollection<DatabaseObjectKind?>>();

    /// <summary>Whether the action is offered on an object of this kind; <c>null</c> is the server.</summary>
    public bool Offers(ContainerActionKind action, DatabaseObjectKind? kind) => Containers.Contains(action)
        && (Targets.TryGetValue(action, out var targets) ? targets : ContainerActions.DefaultTargets(action)).Contains(kind);

    /// <summary>Nothing can be written.</summary>
    public static ItemWriteSupportDto None { get; } = new(false, false, new HashSet<ContainerActionKind>());
}
