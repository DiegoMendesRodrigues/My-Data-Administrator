using System.IO.Compression;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.Engines.ImportExport;

namespace MyDataAdministrator.UnitTests.ImportExport;

/// <summary>The file readers of the import (ADR-MDA-019): RFC 4180, JSON without losing digits, XLSX limits.</summary>
public sealed class ImportReaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(IReadOnlyList<string> Columns, List<string?[]> Rows, List<string?> Errors)> ReadAsync(byte[] bytes, ImportFileOptions options)
    {
        using var stream = new MemoryStream(bytes);
        var opened = await new ImportReaderFactory().OpenAsync(stream, options, Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await using var reader = opened.Value;
        var rows = new List<string?[]>();
        var errors = new List<string?>();
        while (true)
        {
            var read = await reader.ReadAsync(Ct);
            Assert.True(read.IsSuccess, read.Error?.Message);
            if (read.Value.Status == ImportReadStatus.End)
            {
                return ([.. reader.Columns], rows, errors);
            }

            if (read.Value.Status == ImportReadStatus.Row)
            {
                rows.Add([.. reader.Current]);
            }
            else
            {
                errors.Add(read.Value.ErrorCode);
            }
        }
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public async Task Csv_ReadsQuotesDoubledQuotesAndLineBreaksInsideQuotes_WithBom()
    {
        var bytes = new UTF8Encoding(true).GetPreamble().Concat(Utf8("id,name\r\n1,\"a \"\"b\"\"\"\r\n2,\"x\r\ny\"\r\n\r\n3,\r\n")).ToArray();

        var (columns, rows, errors) = await ReadAsync(bytes, new ImportFileOptions(ImportFormat.Csv));

        Assert.Equal(["id", "name"], columns);
        Assert.Equal(["1", "a \"b\""], rows[0]);
        Assert.Equal(["2", "x\r\ny"], rows[1]);
        Assert.Equal(["3", ""], rows[2]);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Csv_WrongFieldCount_IsARowError_AndWithoutHeaderNamesTheColumns()
    {
        var (_, _, errors) = await ReadAsync(Utf8("a,b\n1,2,3\n4,5\n"), new ImportFileOptions(ImportFormat.Csv));
        Assert.Equal(["import.field_count"], errors);

        var (columns, rows, _) = await ReadAsync(Utf8("1;2\n3;4\n"), new ImportFileOptions(ImportFormat.Csv, HasHeader: false, Delimiter: ';'));
        Assert.Equal(["Column 1", "Column 2"], columns);
        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public async Task Tsv_UsesTheTab_AndLatin1CanBeChosen()
    {
        var (_, rows, _) = await ReadAsync(Encoding.Latin1.GetBytes("a\tb\nação\tx\n"), new ImportFileOptions(ImportFormat.Tsv, Encoding: ImportEncoding.Latin1));

        Assert.Equal(["ação", "x"], rows[0]);
    }

    [Fact]
    public async Task Csv_InvalidUtf8_IsFatal_NotSilentlyReplaced()
    {
        using var stream = new MemoryStream(Encoding.Latin1.GetBytes("a,b\nação,x\n"));
        var reader = await new ImportReaderFactory().OpenAsync(stream, new ImportFileOptions(ImportFormat.Csv), Ct);
        var failed = reader.IsFailure;
        if (!failed)
        {
            await using var r = reader.Value;
            var read = await r.ReadAsync(Ct);
            Assert.True(read.IsFailure);
            Assert.Equal("import.encoding_invalid", read.Error!.Code);
        }
        else
        {
            Assert.Equal("import.encoding_invalid", reader.Error!.Code);
        }
    }

    [Fact]
    public async Task Csv_UnclosedQuote_IsFatal_AndAnEmptyFileIsRefused()
    {
        using var open = new MemoryStream(Utf8("a,b\n1,\"oops\n"));
        var opened = await new ImportReaderFactory().OpenAsync(open, new ImportFileOptions(ImportFormat.Csv), Ct);
        await using var reader = opened.Value;
        var read = await reader.ReadAsync(Ct);
        Assert.Equal("import.unclosed_quote", read.Error!.Code);

        using var empty = new MemoryStream();
        Assert.Equal("import.file_empty", (await new ImportReaderFactory().OpenAsync(empty, new ImportFileOptions(ImportFormat.Csv), Ct)).Error!.Code);
    }

    [Fact]
    public async Task Json_KeepsEveryDigit_NullBooleanAndMissingKeys()
    {
        var (columns, rows, errors) = await ReadAsync(
            Utf8("""[{"id":1,"n":12345678901234567890.123456789,"ok":true,"t":"x","z":null},{"id":2}]"""), new ImportFileOptions(ImportFormat.Json));

        Assert.Equal(["id", "n", "ok", "t", "z"], columns);
        Assert.Equal(["1", "12345678901234567890.123456789", "true", "x", null], rows[0]);
        Assert.Equal(["2", null, null, null, null], rows[1]);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Json_NestedValuesAndUnknownKeys_AreRowErrors()
    {
        var (_, rows, errors) = await ReadAsync(
            Utf8("""[{"a":1},{"a":{"b":2}},{"a":3,"extra":1},{"a":4}]"""), new ImportFileOptions(ImportFormat.Json));

        Assert.Equal(["import.value_nested", "import.unknown_key"], errors);
        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public async Task Json_RootThatIsNotAnArrayOfObjects_IsRefused()
    {
        using var stream = new MemoryStream(Utf8("""{"a":1}"""));
        var opened = await new ImportReaderFactory().OpenAsync(stream, new ImportFileOptions(ImportFormat.Json), Ct);
        Assert.True(opened.IsFailure);
        Assert.Equal("import.json_invalid", opened.Error!.Code);
    }

    [Fact]
    public async Task JsonLines_ReadsOneObjectPerLine()
    {
        var (columns, rows, _) = await ReadAsync(Utf8("{\"a\":1,\"b\":\"x\"}\n\n{\"a\":2,\"b\":null}\n"), new ImportFileOptions(ImportFormat.JsonLines));

        Assert.Equal(["a", "b"], columns);
        Assert.Equal(["2", null], rows[1]);
    }

    [Fact]
    public async Task Xlsx_ReadsWhatTheExportWrote_AndListsSheets()
    {
        var bytes = await XlsxBytesAsync();
        using var stream = new MemoryStream(bytes);
        var sheets = new ImportReaderFactory().ListSheets(stream);
        Assert.True(sheets.IsSuccess, sheets.Error?.Message);
        Assert.NotEmpty(sheets.Value);

        var (columns, rows, _) = await ReadAsync(bytes, new ImportFileOptions(ImportFormat.Xlsx));

        Assert.Equal(["id", "name"], columns);
        Assert.Equal(["1", "Ana"], rows[0]);
        Assert.Equal("2", rows[1][0]);
    }

    [Fact]
    public async Task Xlsx_ANonWorkbookOrAZipBomb_IsRefusedBeforeReading()
    {
        using var text = new MemoryStream(Utf8("not a zip"));
        var notZip = await new ImportReaderFactory().OpenAsync(text, new ImportFileOptions(ImportFormat.Xlsx), Ct);
        Assert.Equal("import.file_invalid", notZip.Error!.Code);

        using var bomb = new MemoryStream();
        using (var zip = new ZipArchive(bomb, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("xl/workbook.xml", CompressionLevel.SmallestSize);
            await using var s = entry.Open();
            await s.WriteAsync(new byte[200 * 1024 * 1024], Ct);
        }

        bomb.Position = 0;
        var opened = await new ImportReaderFactory().OpenAsync(bomb, new ImportFileOptions(ImportFormat.Xlsx), Ct);
        Assert.Equal("import.zip_limits", opened.Error!.Code);
    }

    private static async Task<byte[]> XlsxBytesAsync()
    {
        using var stream = new MemoryStream();
        var created = new ExportWriterFactory().Create(
            stream, MyDataAdministrator.Application.Contracts.Export.ExportFormat.Xlsx, new MyDataAdministrator.Application.Contracts.Export.ExportOptions(), new WriterTests.NoLiterals());
        await using (created.Value)
        {
            await created.Value.BeginAsync(
                [new("id", "int", typeof(int), false), new("name", "text", typeof(string), true)], Ct);
            await created.Value.WriteRowAsync([1, "Ana"], Ct);
            await created.Value.WriteRowAsync([2, null], Ct);
            await created.Value.CompleteAsync(Ct);
        }

        return stream.ToArray();
    }
}
