using System.Security.Cryptography;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Import;
using MyDataAdministrator.Application.DataEditing;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.DataImport;

/// <summary>Shared pieces of the import use cases: the file, the mapping check and the conversion of a row.</summary>
internal static class ImportSupport
{
    /// <summary>Default most rows read by one import.</summary>
    public const long DefaultMaxRows = 1_000_000;

    /// <summary>Opens the file for reading, refusing writers while it is open (advisory on Linux).</summary>
    public static Result<FileStream> OpenFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            return Error.Validation("import.path_invalid", "The import file path is not valid.");
        }

        try
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return Error.Validation("import.file_unreadable", "The file does not exist or cannot be read.");
        }
    }

    /// <summary>SHA-256 of the whole file; the stream goes back to the start.</summary>
    public static async Task<string> HashAsync(Stream stream, CancellationToken cancellationToken)
    {
        stream.Position = 0;
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        stream.Position = 0;
        return Convert.ToHexString(hash);
    }

    /// <summary>Whether the mapping names real, mappable columns once each and real file columns.</summary>
    public static Error? ValidateMapping(IReadOnlyList<ImportColumnMapping> mapping, IReadOnlyList<BrowseColumnDto> columns, int sourceCount)
    {
        if (mapping.Count == 0)
        {
            return Error.Validation("import.mapping_invalid", "Map at least one column.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in mapping)
        {
            var column = columns.FirstOrDefault(c => c.Name == m.TargetColumn);
            if (column is null || !EditValueParser.IsEditable(column.Kind) || !seen.Add(m.TargetColumn) || m.SourceIndex < 0 || m.SourceIndex >= sourceCount)
            {
                return Error.Validation("import.mapping_invalid", "The column mapping is not valid.");
            }
        }

        return null;
    }

    /// <summary>Converts one value of the file to the column's type; the error code is set on failure.</summary>
    public static (object? Value, string? ErrorCode) ConvertValue(BrowseValueKind kind, string? dataType, string? text, bool emptyTextIsNull)
    {
        if (text is null)
        {
            return (null, null);
        }

        if (text.Length == 0)
        {
            return kind == BrowseValueKind.Text && !emptyTextIsNull ? (string.Empty, null) : (null, null);
        }

        var parsed = EditValueParser.Parse(kind, text, dataType);
        return parsed.IsSuccess ? (parsed.Value, null) : (null, parsed.Error!.Code);
    }

    /// <summary>Suggests a mapping by equal name, ignoring case.</summary>
    public static List<ImportColumnMapping> Suggest(IReadOnlyList<string> source, IReadOnlyList<BrowseColumnDto> columns)
    {
        var result = new List<ImportColumnMapping>();
        for (var i = 0; i < source.Count; i++)
        {
            var target = columns.FirstOrDefault(c => EditValueParser.IsEditable(c.Kind) && string.Equals(c.Name, source[i], StringComparison.OrdinalIgnoreCase));
            if (target is not null && result.All(r => r.TargetColumn != target.Name))
            {
                result.Add(new ImportColumnMapping(i, target.Name));
            }
        }

        return result;
    }
}
