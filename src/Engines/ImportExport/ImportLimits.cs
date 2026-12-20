namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>Limits that protect the import from hostile or accidental files (ADR-MDA-019).</summary>
internal static class ImportLimits
{
    /// <summary>Largest file accepted.</summary>
    public const long MaxFileBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>Most columns in a file.</summary>
    public const int MaxColumns = 1_024;

    /// <summary>Largest field, in characters.</summary>
    public const int MaxFieldChars = 1024 * 1024;

    /// <summary>Largest record, in characters; stops an unclosed quote from swallowing the file.</summary>
    public const int MaxRecordChars = 4 * 1024 * 1024;

    /// <summary>Most entries in an XLSX package.</summary>
    public const int MaxZipEntries = 10_000;

    /// <summary>Largest uncompressed size of an XLSX package.</summary>
    public const long MaxZipUncompressedBytes = 1024L * 1024 * 1024;

    /// <summary>Largest compression ratio of one entry.</summary>
    public const int MaxZipRatio = 100;

    /// <summary>Largest shared strings table, which the XLSX reader keeps in memory.</summary>
    public const long MaxSharedStringsBytes = 256L * 1024 * 1024;
}
