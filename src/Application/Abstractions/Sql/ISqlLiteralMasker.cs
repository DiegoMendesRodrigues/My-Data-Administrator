using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>A statement with values and comments replaced by markers.</summary>
/// <param name="Text">The masked text.</param>
/// <param name="Originals">Marker to original text; kept in memory only.</param>
public sealed record MaskedSql(string Text, IReadOnlyDictionary<string, string> Originals);

/// <summary>Replaces what may carry data before a statement leaves the computer (ADR-MDA-049).</summary>
public interface ISqlLiteralMasker
{
    /// <summary>
    /// Replaces literals and comments with <c>[[vN]]</c> and, when <paramref name="maskNames"/> is set, identifiers with
    /// <c>[[nN]]</c>. <paramref name="originals"/> accumulates the markers across calls, so the same value keeps its marker.
    /// Fails when the text cannot be read with certainty.
    /// </summary>
    Result<MaskedSql> Mask(string connectorId, string sql, bool maskNames, IDictionary<string, string> originals);
}
