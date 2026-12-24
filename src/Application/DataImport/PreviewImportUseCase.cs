using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Import;
using MyDataAdministrator.Application.DataBrowsing;
using MyDataAdministrator.Application.DataEditing;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.DataImport;

/// <summary>Reads the first rows of a file and suggests a mapping to the table (RF-MDA-032). Writes nothing.</summary>
internal sealed class PreviewImportUseCase(ISessionManager sessions, IImportReaderFactory readers) : IPreviewImportUseCase
{
    public async Task<Result<ImportPreviewDto>> ExecuteAsync(ImportPreviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Without a table only the file is read, with a larger sample: it is what the types of a new table come from.
        var newTable = string.IsNullOrWhiteSpace(request.ObjectId);
        if (request.MaxRows < 1 || request.MaxRows > (newTable ? 10_000 : 100))
        {
            return Error.Validation("import.request_invalid", "The preview request is not valid.");
        }

        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!handle.Capabilities.GetState(CapabilityKeys.DataImport).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.DataImport);
        }

        IReadOnlyList<BrowseColumnDto> columns = [];
        if (!newTable)
        {
            var loaded = await BrowseTableDataUseCase.LoadColumnsAsync(handle, request.ObjectId, null, cancellationToken);
            if (loaded.IsFailure)
            {
                return loaded.IsCancelled ? Result<ImportPreviewDto>.Cancelled() : loaded.Error!;
            }

            columns = loaded.Value;
        }

        var opened = ImportSupport.OpenFile(request.FilePath);
        if (opened.IsFailure)
        {
            return opened.Error!;
        }

        await using var file = opened.Value;
        IReadOnlyList<string> sheets = [];
        if (request.Options.Format == ImportFormat.Xlsx)
        {
            var listed = readers.ListSheets(file);
            if (listed.IsFailure)
            {
                return listed.Error!;
            }

            sheets = listed.Value;
        }

        var reader = await readers.OpenAsync(file, request.Options, cancellationToken);
        if (reader.IsFailure)
        {
            return reader.IsCancelled ? Result<ImportPreviewDto>.Cancelled() : reader.Error!;
        }

        await using var source = reader.Value;
        var rows = new List<IReadOnlyList<string?>>();
        while (rows.Count < request.MaxRows)
        {
            var read = await source.ReadAsync(cancellationToken);
            if (read.IsFailure)
            {
                return read.IsCancelled ? Result<ImportPreviewDto>.Cancelled() : read.Error!;
            }

            if (read.Value.Status == ImportReadStatus.End)
            {
                break;
            }

            if (read.Value.Status == ImportReadStatus.Row)
            {
                rows.Add([.. source.Current]);
            }
        }

        return new ImportPreviewDto(
            source.Columns,
            rows,
            [.. columns.Select(c => new ImportTargetColumnDto(c.Name, c.DataType, c.IsPrimaryKey, EditValueParser.IsEditable(c.Kind)))],
            ImportSupport.Suggest(source.Columns, columns),
            sheets);
    }
}
