using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>Creates the writer of each format.</summary>
internal sealed class ExportWriterFactory : IExportWriterFactory
{
    public Result<IExportWriter> Create(Stream output, ExportFormat format, ExportOptions options, ISqlLiteralFormatter literals)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(literals);
        switch (format)
        {
            case ExportFormat.Csv:
                return Result<IExportWriter>.Success(new DelimitedWriter(output, ',', options));
            case ExportFormat.Tsv:
                return Result<IExportWriter>.Success(new DelimitedWriter(output, '\t', options));
            case ExportFormat.Json:
                return Result<IExportWriter>.Success(new JsonExportWriter(output, lines: false));
            case ExportFormat.JsonLines:
                return Result<IExportWriter>.Success(new JsonExportWriter(output, lines: true));
            case ExportFormat.Xlsx:
                return Result<IExportWriter>.Success(new XlsxExportWriter(output));
            case ExportFormat.Insert:
                if (string.IsNullOrWhiteSpace(options.InsertTarget))
                {
                    return Error.Validation("export.insert_target_required", "The INSERT export needs the name of the target table.");
                }

                return Result<IExportWriter>.Success(new InsertScriptWriter(output, options.InsertTarget, literals));
            default:
                return Error.Unsupported("export.format_unsupported", "The export format is not supported.");
        }
    }
}
