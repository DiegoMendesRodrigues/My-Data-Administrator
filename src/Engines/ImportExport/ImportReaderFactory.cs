using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>Opens the reader of a file format (ADR-MDA-019).</summary>
internal sealed class ImportReaderFactory : IImportReaderFactory
{
    public Task<Result<IImportReader>> OpenAsync(Stream input, ImportFileOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        if (input.CanSeek && input.Length > ImportLimits.MaxFileBytes)
        {
            return Task.FromResult<Result<IImportReader>>(Error.Validation("import.file_too_large", "The file is larger than the limit."));
        }

        return options.Format switch
        {
            ImportFormat.Csv or ImportFormat.Tsv => DelimitedImportReader.OpenAsync(input, options, cancellationToken),
            ImportFormat.Json or ImportFormat.JsonLines => JsonImportReader.OpenAsync(input, options, cancellationToken),
            ImportFormat.Xlsx => Task.FromResult(XlsxImportReader.Open(input, options)),
            _ => Task.FromResult<Result<IImportReader>>(Error.Validation("import.format_unsupported", "The format is not supported.")),
        };
    }

    public Result<IReadOnlyList<string>> ListSheets(Stream input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return XlsxImportReader.ListSheets(input);
    }
}
