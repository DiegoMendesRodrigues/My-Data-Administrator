using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Queries;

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
