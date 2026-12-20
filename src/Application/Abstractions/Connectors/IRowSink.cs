namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// Receives the rows of a streamed read one at a time (RNF-MDA-007): nothing is buffered by the connector.
/// The row array is reused for the next row, so the sink must not keep it.
/// </summary>
public interface IRowSink
{
    /// <summary>Called once, before the first row, with the columns of the result set.</summary>
    ValueTask BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken);

    /// <summary>Receives one row. Returns false to stop the read (a row limit was reached).</summary>
    ValueTask<bool> WriteRowAsync(object?[] row, CancellationToken cancellationToken);
}

/// <summary>How a streamed read ended.</summary>
/// <param name="Rows">Rows delivered to the sink.</param>
/// <param name="Stopped">Whether the sink stopped the read before the end.</param>
public sealed record StreamSummary(long Rows, bool Stopped);

/// <summary>
/// Writes SQL literals and names the way the connector's dialect needs them (INSERT scripts). Pure: no I/O.
/// </summary>
public interface ISqlLiteralFormatter
{
    /// <summary>Quotes one identifier.</summary>
    string QuoteIdentifier(string name);

    /// <summary>Quotes the qualified name of a table or view from its connector object ID, or null when the ID is not one.</summary>
    string? QuoteObject(string objectId);

    /// <summary>Formats a value as a literal. <paramref name="warning"/> is set when the value could not be written without loss.</summary>
    string FormatLiteral(object? value, out string? warning);
}
