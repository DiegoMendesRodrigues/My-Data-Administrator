using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Errors that writing one document or one key can end with, the same for every connector (ADR-MDA-080, ADR-MDA-081).</summary>
public static class ItemEditErrors
{
    /// <summary>The item changed since it was read: nothing was written.</summary>
    public const string ConflictCode = "edit.conflict";

    /// <summary>The write was sent and no answer came: it may or may not have happened.</summary>
    public const string ResultUnknownCode = "edit.result_unknown";

    /// <summary>The server refused the write: nothing was changed.</summary>
    public const string RejectedCode = "edit.rejected";

    /// <summary>The removal of a list item stopped half way and left a marker in the list.</summary>
    public const string MarkerLeftCode = "edit.marker_left";

    /// <summary>The item changed since it was read.</summary>
    public static Error Conflict { get; } =
        Error.Conflict(ConflictCode, "The item was changed or removed by someone else since it was read; nothing was written. Read it again.");

    /// <summary>The answer of a write that was sent never came.</summary>
    public static Error ResultUnknown { get; } =
        new(ResultUnknownCode, "The server did not answer: the change may or may not have been written. Read the item again; it is never sent twice.", ErrorCategory.Network);

    /// <summary>The server refused the write.</summary>
    public static Error Rejected(string reason) => new(RejectedCode, $"The server refused the change: {reason}", ErrorCategory.Provider);
}

/// <summary>What a document change does.</summary>
public enum DocumentChangeKind
{
    /// <summary>Changes fields of an existing document.</summary>
    Update,

    /// <summary>Adds one document.</summary>
    Insert,

    /// <summary>Removes one document.</summary>
    Delete,
}

/// <summary>A change of one document. Texts are Extended JSON.</summary>
/// <param name="Kind">What to do.</param>
/// <param name="Original">The document as it was read; for an update or a delete.</param>
/// <param name="Edited">The document as the user wrote it; for an update or an insert.</param>
public sealed record DocumentChange(DocumentChangeKind Kind, string? Original, string? Edited)
{
    /// <summary>Revision read with the document, where the server has one (ADR-MDA-096).</summary>
    public string? Version { get; init; }

    /// <summary>Partition of the document, where the server has one.</summary>
    public string? PartitionKey { get; init; }
}

/// <summary>One top-level field that a change writes or removes.</summary>
/// <param name="Field">Field name.</param>
/// <param name="Before">Value in canonical Extended JSON, or <c>null</c> when the field does not exist yet.</param>
/// <param name="After">New value, or <c>null</c> when the field is removed.</param>
public sealed record DocumentFieldChange(string Field, string? Before, string? After);

/// <summary>Why a document cannot be edited.</summary>
public enum DocumentReadOnlyReason
{
    /// <summary>It can be edited.</summary>
    None,

    /// <summary>Its text is above the edit limit.</summary>
    TooLarge,

    /// <summary>The collection is a view.</summary>
    View,

    /// <summary>The collection is a time series.</summary>
    TimeSeries,

    /// <summary>Its content cannot be shown as a JSON object; it can only be removed.</summary>
    NotEditable,
}

/// <summary>One document as read for editing.</summary>
/// <param name="Text">Canonical Extended JSON, which keeps every BSON type.</param>
/// <param name="DuplicateText">The same without <c>_id</c>, to insert a copy.</param>
/// <param name="ReadOnly">Why it cannot be edited.</param>
public sealed record DocumentSnapshot(string Text, string DuplicateText, DocumentReadOnlyReason ReadOnly)
{
    /// <summary>Revision of the document, where the server has one.</summary>
    public string? Version { get; init; }

    /// <summary>Partition of the document, where the server has one.</summary>
    public string? PartitionKey { get; init; }
}

/// <summary>Writes one document at a time (RF-MDA-031, ADR-MDA-080). The editor of commands stays read-only.</summary>
public interface IDocumentEditProvider
{
    /// <summary>Reads again the document with the id a browsed row carries.</summary>
    Task<Result<DocumentSnapshot>> ReadAsync(IDatabaseSession session, string objectId, string documentId, CancellationToken cancellationToken);

    /// <summary>Checks a change and says which fields it writes; touches no server.</summary>
    Result<IReadOnlyList<DocumentFieldChange>> Compare(DocumentChange change);

    /// <summary>
    /// Writes the change once, only if the document still has the values that were read. Errors use <see cref="ItemEditErrors"/>;
    /// cancelling after the send leaves the result unknown.
    /// </summary>
    Task<Result<Unit>> ApplyAsync(IDatabaseSession session, string objectId, DocumentChange change, CancellationToken cancellationToken);
}

/// <summary>Types of a key.</summary>
public enum KeyKind
{
    /// <summary>Text (the string type).</summary>
    String,

    /// <summary>Fields and values.</summary>
    Hash,

    /// <summary>Items by position.</summary>
    List,

    /// <summary>Unique members.</summary>
    Set,

    /// <summary>Members with a score.</summary>
    SortedSet,

    /// <summary>Stream: entries are added and removed, never changed.</summary>
    Stream,

    /// <summary>Another type, read only.</summary>
    Other,
}

/// <summary>One field, item or member of a key.</summary>
/// <param name="Index">Position, in a list.</param>
/// <param name="Name">Field name of a hash.</param>
/// <param name="Value">Value of a field or item, or the member of a set.</param>
/// <param name="Score">Score of a sorted set member.</param>
/// <param name="ReadOnly">Binary, too large or with its own expiry: shown and never written.</param>
public sealed record KeyItem(long Index, byte[]? Name, byte[]? Value, double? Score, bool ReadOnly);

/// <summary>One key as read for editing.</summary>
/// <param name="Database">Logical database.</param>
/// <param name="Key">Key name, as bytes.</param>
/// <param name="Type">Type.</param>
/// <param name="TimeToLive">Time left before it expires, or <c>null</c>.</param>
/// <param name="Length">Fields, items or members; bytes for text.</param>
/// <param name="Text">Value of a text key; <c>null</c> when it is above the limit.</param>
/// <param name="Items">Fields, items or members read.</param>
public sealed record KeySnapshot(int Database, byte[] Key, KeyKind Type, TimeSpan? TimeToLive, long Length, byte[]? Text, IReadOnlyList<KeyItem> Items)
{
    /// <summary>Consumer groups of a stream.</summary>
    public IReadOnlyList<byte[]> Groups { get; init; } = [];
}

/// <summary>What a key change does.</summary>
public enum KeyChangeKind
{
    /// <summary>Replaces the text, keeping the expiry.</summary>
    SetText,

    /// <summary>Adds a hash field.</summary>
    HashAdd,

    /// <summary>Changes a hash field.</summary>
    HashSet,

    /// <summary>Removes a hash field.</summary>
    HashRemove,

    /// <summary>Adds at the start of a list.</summary>
    ListPushHead,

    /// <summary>Adds at the end of a list.</summary>
    ListPushTail,

    /// <summary>Changes the item at a position.</summary>
    ListSet,

    /// <summary>Removes the item at a position.</summary>
    ListRemove,

    /// <summary>Adds a set member.</summary>
    SetAdd,

    /// <summary>Removes a set member.</summary>
    SetRemove,

    /// <summary>Adds a sorted set member.</summary>
    SortedSetAdd,

    /// <summary>Changes the score of a member.</summary>
    SortedSetScore,

    /// <summary>Removes a sorted set member.</summary>
    SortedSetRemove,

    /// <summary>Creates a key that does not exist.</summary>
    Create,

    /// <summary>Removes the key.</summary>
    DeleteKey,

    /// <summary>Sets the expiry.</summary>
    SetExpiry,

    /// <summary>Removes the expiry.</summary>
    RemoveExpiry,

    /// <summary>Adds an entry to a stream; the value is a JSON object of text fields.</summary>
    StreamAdd,

    /// <summary>Removes an entry of a stream; the field is its id.</summary>
    StreamRemove,

    /// <summary>Removes the oldest entries of a stream.</summary>
    StreamTrim,

    /// <summary>Creates a consumer group; the field is its name and the value where it starts.</summary>
    GroupCreate,

    /// <summary>Removes a consumer group; the field is its name.</summary>
    GroupRemove,

    /// <summary>Renames the key, never over another one; the value is the new name.</summary>
    Rename,
}

/// <summary>A change of one key, with what was read so that it can be confirmed unchanged.</summary>
/// <param name="Database">Logical database.</param>
/// <param name="Key">Key name.</param>
/// <param name="Type">Type of the key.</param>
/// <param name="Kind">What to do.</param>
public sealed record KeyChange(int Database, byte[] Key, KeyKind Type, KeyChangeKind Kind)
{
    /// <summary>Hash field.</summary>
    public byte[]? Field { get; init; }

    /// <summary>Value or member as it was read.</summary>
    public byte[]? OldValue { get; init; }

    /// <summary>New value or member.</summary>
    public byte[]? NewValue { get; init; }

    /// <summary>Score as it was read.</summary>
    public double? OldScore { get; init; }

    /// <summary>New score.</summary>
    public double? NewScore { get; init; }

    /// <summary>Position in a list.</summary>
    public long? Index { get; init; }

    /// <summary>Length of a list as it was read.</summary>
    public long? Length { get; init; }

    /// <summary>Item before the position, as it was read.</summary>
    public byte[]? Previous { get; init; }

    /// <summary>Item after the position, as it was read.</summary>
    public byte[]? Next { get; init; }

    /// <summary>Seconds to live, to set the expiry or for a new key.</summary>
    public long? TtlSeconds { get; init; }

    /// <summary>Entries a stream keeps after trimming.</summary>
    public long? Keep { get; init; }
}

/// <summary>Writes one key at a time (RF-MDA-031, ADR-MDA-081). The command envelopes stay read-only.</summary>
public interface IKeyValueEditProvider
{
    /// <summary>Reads a key with the name a browsed row carries.</summary>
    Task<Result<KeySnapshot>> ReadAsync(
        IDatabaseSession session, int database, byte[] key, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Writes the change once, only if the key still is as it was read. Errors use <see cref="ItemEditErrors"/>.</summary>
    Task<Result<Unit>> ApplyAsync(IDatabaseSession session, KeyChange change, CancellationToken cancellationToken);
}
