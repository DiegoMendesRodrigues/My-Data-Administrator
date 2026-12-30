namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// A text too long to be shown whole in a page of rows: only its beginning was kept (ADR-MDA-094). It is never written back,
/// and reads in streaming (export, transfer, comparison) bring the whole value instead.
/// </summary>
/// <param name="Head">The beginning of the text.</param>
/// <param name="Length">Characters of the whole value.</param>
public sealed record TruncatedText(string Head, long Length)
{
    /// <inheritdoc />
    public override string ToString() => Head + "… [truncated]";
}
