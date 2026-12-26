using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Comparison;

namespace MyDataAdministrator.Application.Abstractions.Schema;

/// <summary>A compared column, as far as normalizing its values goes.</summary>
/// <param name="SourceKind">Kind in the source.</param>
/// <param name="TargetKind">Kind in the target.</param>
/// <param name="SourceType">Type in the source.</param>
/// <param name="TargetType">Type in the target.</param>
/// <param name="IsKey">Whether it identifies the row.</param>
public sealed record RowColumnRule(BrowseValueKind SourceKind, BrowseValueKind TargetKind, string? SourceType, string? TargetType, bool IsKey);

/// <summary>Hashes of one row.</summary>
/// <param name="Key">Hash of the key columns.</param>
/// <param name="Values">Hash of the other compared columns.</param>
public readonly record struct RowHashes(UInt128 Key, UInt128 Values);

/// <summary>Where a row of the target stands.</summary>
public enum RowMatch
{
    /// <summary>Equal to the source row with the same key.</summary>
    Same,

    /// <summary>Same key, other values.</summary>
    Different,

    /// <summary>The source has no such key.</summary>
    OnlyTarget,

    /// <summary>Another target row already had this key.</summary>
    DuplicateKey,
}

/// <summary>Creates comparisons of the rows of two tables by hashes, without ordering them (ADR-MDA-076).</summary>
public interface IRowComparer
{
    /// <summary>Whether values of these two columns can be compared at all.</summary>
    bool IsComparable(RowColumnRule rule, string sourceConnector, string targetConnector);

    /// <summary>Starts a comparison; rows are given with one value per rule, in order.</summary>
    IRowComparison Create(
        IReadOnlyList<RowColumnRule> rules, string sourceConnector, string targetConnector, DataCompareOptions options, int capacity);
}

/// <summary>One comparison: normalizes, hashes and remembers 32 bytes per source row.</summary>
public interface IRowComparison
{
    /// <summary>Hashes a row. False when a value of <paramref name="badColumn"/> has no safe equivalence.</summary>
    bool TryHash(IReadOnlyList<object?> row, bool fromSource, out RowHashes hashes, out int badColumn);

    /// <summary>Remembers a source row. False when its key was already there.</summary>
    bool AddSource(RowHashes hashes);

    /// <summary>Classifies a target row against the source rows.</summary>
    RowMatch AddTarget(RowHashes hashes, out UInt128 sourceValues);

    /// <summary>Whether no target row had this source key.</summary>
    bool IsOnlyInSource(UInt128 key);

    /// <summary>Source rows that no target row matched.</summary>
    long OnlyInSource { get; }

    /// <summary>Whether the two values of a column are equal once normalized.</summary>
    bool AreEqual(int column, object? source, object? target);

    /// <summary>The value to write in the target, cut to the precision its column holds.</summary>
    object? ForTarget(int column, object? value);
}
