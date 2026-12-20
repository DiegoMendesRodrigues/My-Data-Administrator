using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Export;

/// <summary>Writes the rows of one export to a stream, one at a time (RNF-MDA-007).</summary>
public interface IExportWriter : IAsyncDisposable
{
    /// <summary>Conversions made so far, aggregated by column and kind.</summary>
    IReadOnlyList<ExportWarningDto> Warnings { get; }

    /// <summary>Most data rows the format can hold, or <c>null</c> for no limit.</summary>
    long? RowCapacity => null;

    /// <summary>Writes the start of the file.</summary>
    Task BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken);

    /// <summary>Writes one row. The array is reused by the caller.</summary>
    Task WriteRowAsync(object?[] row, CancellationToken cancellationToken);

    /// <summary>Writes the end of the file and flushes.</summary>
    Task CompleteAsync(CancellationToken cancellationToken);
}

/// <summary>Creates the writer of a format.</summary>
public interface IExportWriterFactory
{
    /// <summary>Creates a writer over <paramref name="output"/>; fails when the format needs something that is missing.</summary>
    Result<IExportWriter> Create(Stream output, ExportFormat format, ExportOptions options, ISqlLiteralFormatter literals);
}
