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
    public async Task JsonLines_AcceptsEveryLineEnd_AndStopsAtALineAboveTheLimit()
    {
        var pad = new string(' ', 16 * 1024 - 8);
        var (_, rows, _) = await ReadAsync(Utf8("{\"a\":1}" + pad[..^1] + "\r\n{\"a\":2}\r{\"a\":3}\n\n{\"a\":4}"), new ImportFileOptions(ImportFormat.JsonLines));
        Assert.Equal(["1", "2", "3", "4"], rows.Select(r => r[0]!));

        // An endless line: only a little more than the limit may be read from the file.
        await using var endless = new EndlessStream();
        var opened = await new ImportReaderFactory().OpenAsync(endless, new ImportFileOptions(ImportFormat.JsonLines), Ct);
        Assert.Equal("import.record_too_large", opened.Error!.Code);
        Assert.InRange(endless.Position, 1, 8L * 1024 * 1024);
    }

    private sealed class EndlessStream : MemoryStream
    {
        private long _read;

        public override long Position { get => _read; set => _read = value; }

        public override long Length => 1024L * 1024 * 1024;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_read >= Length)
            {
                return ValueTask.FromResult(0);
            }

            buffer.Span.Fill((byte)'a');
            _read += buffer.Length;
            return ValueTask.FromResult(buffer.Length);
        }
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

    [Fact]
    public async Task Xlsx_BrokenXml_IsRefused()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await using var part = await zip.CreateEntry("xl/workbook.xml").OpenAsync(Ct);
            await part.WriteAsync(Utf8("<workbook><sheets>"), Ct);
        }

        stream.Position = 0;
        var opened = await new ImportReaderFactory().OpenAsync(stream, new ImportFileOptions(ImportFormat.Xlsx), Ct);

        Assert.Equal("import.file_invalid", opened.Error!.Code);
    }

    [Fact]
    public async Task Xlsx_APartThatLiesAboutItsSize_GivesOnlyWhatItDeclares()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry("xl/workbook.xml");
            await using var part = await zip.CreateEntry("xl/sharedStrings.xml", CompressionLevel.Fastest).OpenAsync(Ct);
            var block = new byte[1024 * 1024];
            for (var i = 0; i < 300; i++)
            {
                await part.WriteAsync(block, Ct);
            }
        }

        // The size in the directory of the package is only a declaration: say that 300 MiB are 1,000 bytes.
        var bytes = stream.ToArray();
        var declared = BitConverter.GetBytes(300 * 1024 * 1024);
        for (var at = bytes.AsSpan().IndexOf(declared); at >= 0; at = bytes.AsSpan().IndexOf(declared))
        {
            BitConverter.GetBytes(1_000).CopyTo(bytes, at);
        }

        // The runtime never gives more than the declared size, so the limits checked on it hold.
        using var package = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        await using var content = await package.GetEntry("xl/sharedStrings.xml")!.OpenAsync(Ct);
        using var read = new MemoryStream();
        await content.CopyToAsync(read, Ct);

        Assert.Equal(1_000, read.Length);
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

    // The first part of the sheet is fine: the damage only shows while the rows are read.
    [Theory]
    [InlineData("</sheetData>", "<c></sheetData>")]
    [InlineData("</worksheet>", "")]
    [InlineData("</sheetData></worksheet>", "")]
    [InlineData("</row></sheetData>", "")]
    [InlineData("</sheetData>", "\u0001</sheetData>")]
    public async Task Xlsx_ASheetThatBreaksInTheMiddle_IsAResult_NeverAnException(string find, string replace)
    {
        using var stream = new MemoryStream();
        await stream.WriteAsync(await XlsxBytesAsync(), Ct);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.Entries.Single(e => e.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal));
            var name = entry.FullName;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = await reader.ReadToEndAsync(Ct);
            }

            var at = xml.LastIndexOf(find, StringComparison.Ordinal);
            Assert.True(at > 0, xml);
            entry.Delete();
            await using var part = zip.CreateEntry(name).Open();
            await part.WriteAsync(Utf8(xml[..at] + replace + (replace.Length == 0 ? string.Empty : xml[(at + find.Length)..])), Ct);
        }

        stream.Position = 0;
        var opened = await new ImportReaderFactory().OpenAsync(stream, new ImportFileOptions(ImportFormat.Xlsx), Ct);
        var codes = new List<string?> { opened.Error?.Code };
        if (opened.IsSuccess)
        {
            await using (opened.Value)
            {
                for (var i = 0; i < 5; i++)
                {
                    var read = await opened.Value.ReadAsync(Ct);
                    codes.Add(read.Error?.Code);
                    if (read.IsFailure || read.Value.Status == ImportReadStatus.End)
                    {
                        break;
                    }
                }
            }
        }

        Assert.Equal("import.file_invalid", codes[^1]);
    }

    [Fact]
    public async Task Csv_ATableOfOneColumnWithNulls_ComesBackWithEveryRow()
    {
        using var stream = new MemoryStream();
        var created = new ExportWriterFactory().Create(
            stream, MyDataAdministrator.Application.Contracts.Export.ExportFormat.Csv, new MyDataAdministrator.Application.Contracts.Export.ExportOptions(), new WriterTests.NoLiterals());
        await using (created.Value)
        {
            await created.Value.BeginAsync([new("name", "text", typeof(string), true)], Ct);
            foreach (var value in new[] { "a", null, "", "b" })
            {
                await created.Value.WriteRowAsync([value], Ct);
            }

            await created.Value.CompleteAsync(Ct);
        }

        var (_, rows, _) = await ReadAsync(stream.ToArray(), new ImportFileOptions(ImportFormat.Csv));

        Assert.Equal(4, rows.Count);
        Assert.Equal(["a", "b"], [rows[0][0], rows[3][0]]);
    }
}
