using System.Globalization;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.Engines.ImportExport;

namespace MyDataAdministrator.UnitTests.ImportExport;

/// <summary>The text writers of the export (ADR-MDA-019): RFC 4180, formula protection, JSON and invariant culture.</summary>
public sealed class WriterTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly ColumnDefinition[] Columns =
    [
        new("id", "int", typeof(int), false),
        new("name", "text", typeof(string), true),
    ];

    private static async Task<(string Text, IReadOnlyList<ExportWarningDto> Warnings)> WriteAsync(
        ExportFormat format, ExportOptions options, IReadOnlyList<ColumnDefinition> columns, params object?[][] rows)
    {
        using var stream = new MemoryStream();
        var created = new ExportWriterFactory().Create(stream, format, options, new NoLiterals());
        Assert.True(created.IsSuccess, created.Error?.Message);
        var writer = created.Value;
        await using (writer)
        {
            await writer.BeginAsync(columns, Ct);
            foreach (var row in rows)
            {
                await writer.WriteRowAsync(row, Ct);
            }

            await writer.CompleteAsync(Ct);
            return (new UTF8Encoding(false).GetString(stream.ToArray()), writer.Warnings);
        }
    }

    [Fact]
    public async Task Csv_QuotesFields_PerRfc4180()
    {
        var (text, _) = await WriteAsync(ExportFormat.Csv, new ExportOptions(Bom: false), Columns,
            [1, "plain"], [2, "has,comma"], [3, "has \"quote\""], [4, "two\r\nlines"], [5, null]);

        Assert.Equal("id,name\r\n1,plain\r\n2,\"has,comma\"\r\n3,\"has \"\"quote\"\"\"\r\n4,\"two\r\nlines\"\r\n5,\r\n", text);
    }

    [Fact]
    public async Task Csv_BomHeaderAndTsv_FollowTheOptions()
    {
        using var stream = new MemoryStream();
        var writer = new ExportWriterFactory().Create(stream, ExportFormat.Tsv, new ExportOptions(Header: false, Bom: true), new NoLiterals()).Value;
        await using (writer)
        {
            await writer.BeginAsync(Columns, Ct);
            await writer.WriteRowAsync([1, "a\tb"], Ct);
            await writer.CompleteAsync(Ct);
        }

        var bytes = stream.ToArray();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("1\t\"a\tb\"\r\n", Encoding.UTF8.GetString(bytes[3..]));
    }

    [Fact]
    public async Task Csv_ProtectsTextThatWouldRunAsAFormula_AndCountsIt()
    {
        var (text, warnings) = await WriteAsync(ExportFormat.Csv, new ExportOptions(Bom: false), Columns,
            [1, "=SUM(A1)"], [2, "-5 apples"], [3, "safe"], [4, "@cmd"]);

        Assert.Contains("1,'=SUM(A1)", text, StringComparison.Ordinal);
        Assert.Contains("3,safe", text, StringComparison.Ordinal);
        var warning = Assert.Single(warnings);
        Assert.Equal(new ExportWarningDto("name", "formula_protected", 3, 1), warning);
    }

    [Fact]
    public async Task Csv_ProtectsTheHeaderAndCharacters()
    {
        ColumnDefinition[] columns = [new("=1+1", "text", typeof(string), true), new("c", "char", typeof(char), true)];

        Assert.Equal("'=1+1,c\r\n\"'\n=2\",'=\r\n", (await WriteAsync(ExportFormat.Csv, new ExportOptions(Bom: false), columns, ["\n=2", '='])).Text);
    }

    [Fact]
    public async Task Csv_DoesNotTouchNumbers_AndCanSkipTheProtection()
    {
        var numbers = await WriteAsync(ExportFormat.Csv, new ExportOptions(Bom: false), [new("n", "int", typeof(int), false)], [-5]);
        Assert.Equal("n\r\n-5\r\n", numbers.Text);
        Assert.Empty(numbers.Warnings);

        var off = await WriteAsync(ExportFormat.Csv, new ExportOptions(Bom: false, ProtectFormulas: false), Columns, [1, "=1+1"]);
        Assert.Contains("1,=1+1", off.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Values_AreWrittenWithTheInvariantCulture_WhateverTheThreadCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pt-BR");
        try
        {
            var columns = new ColumnDefinition[]
            {
                new("d", "decimal", typeof(decimal), false), new("f", "double", typeof(double), false),
                new("t", "datetime", typeof(DateTime), false), new("o", "datetimeoffset", typeof(DateTimeOffset), false),
                new("b", "bytes", typeof(byte[]), false), new("g", "bool", typeof(bool), false),
            };
            var (text, warnings) = await WriteAsync(ExportFormat.Csv, new ExportOptions(Header: false, Bom: false), columns,
                [1234.5600m, 0.1 + 0.2, new DateTime(2026, 12, 20, 8, 30, 0, DateTimeKind.Utc), new DateTimeOffset(2026, 12, 20, 8, 30, 0, TimeSpan.FromHours(-3)), new byte[] { 1, 255 }, true]);

            Assert.Equal("1234.5600,0.30000000000000004,2026-12-20T08:30:00.0000000Z,2026-12-20T08:30:00.0000000-03:00,Af8=,true\r\n", text);
            Assert.Empty(warnings);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task UnknownTypes_AreWrittenAsText_WithAWarning()
    {
        var (text, warnings) = await WriteAsync(ExportFormat.Csv, new ExportOptions(Header: false, Bom: false),
            [new("x", "range", typeof(object), true)], [new int[] { 1 }.GetType()]);

        Assert.StartsWith("System.Int32[]", text, StringComparison.Ordinal);
        Assert.Equal("unsupported_type", Assert.Single(warnings).Kind);
    }

    [Fact]
    public async Task Json_IsOneArrayOfObjects_WithTypedValues()
    {
        var columns = new ColumnDefinition[]
        {
            new("id", "int", typeof(int), false), new("price", "decimal", typeof(decimal), false),
            new("name", "text", typeof(string), true), new("ok", "bool", typeof(bool), false), new("at", "datetime", typeof(DateTime), true),
        };
        var (text, _) = await WriteAsync(ExportFormat.Json, new ExportOptions(), columns,
            [1, 10.50m, "a \"b\"", true, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)], [2, 0m, null, false, null]);

        using var doc = JsonDocument.Parse(text);
        var rows = doc.RootElement.EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal(1, rows[0].GetProperty("id").GetInt32());
        Assert.Equal(10.50m, rows[0].GetProperty("price").GetDecimal());
        Assert.Equal("a \"b\"", rows[0].GetProperty("name").GetString());
        Assert.True(rows[0].GetProperty("ok").GetBoolean());
        Assert.Equal("2026-01-02T03:04:05.0000000Z", rows[0].GetProperty("at").GetString());
        Assert.Equal(JsonValueKind.Null, rows[1].GetProperty("name").ValueKind);
    }

    [Fact]
    public async Task Json_WithNoRows_IsAnEmptyArray()
    {
        var (text, _) = await WriteAsync(ExportFormat.Json, new ExportOptions(), Columns);

        Assert.Equal("[]", text.Trim());
    }

    [Fact]
    public async Task JsonLines_IsOneObjectPerLine()
    {
        var (text, _) = await WriteAsync(ExportFormat.JsonLines, new ExportOptions(), Columns, [1, "a"], [2, null], [3, "c"]);

        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.Equal("""{"id":1,"name":"a"}""", lines[0]);
        Assert.Equal("""{"id":2,"name":null}""", lines[1]);
        Assert.Equal(3, JsonDocument.Parse(lines[2]).RootElement.GetProperty("id").GetInt32());
    }

    [Theory]
    [InlineData(ExportFormat.Json)]
    [InlineData(ExportFormat.JsonLines)]
    public async Task Json_ReachesTheStreamInBlocks_WithoutLosingRows(ExportFormat format)
    {
        const int Rows = 20_000;
        using var stream = new WriteCountingStream();
        var writer = new ExportWriterFactory().Create(stream, format, new ExportOptions(), new NoLiterals()).Value;
        await using (writer)
        {
            await writer.BeginAsync(Columns, Ct);
            for (var i = 0; i < Rows; i++)
            {
                await writer.WriteRowAsync([i, "row"], Ct);
            }

            await writer.CompleteAsync(Ct);
        }

        var text = Encoding.UTF8.GetString(stream.ToArray());
        Assert.InRange(stream.Writes, 2, 20);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        var ids = format == ExportFormat.Json
            ? JsonDocument.Parse(text).RootElement.EnumerateArray().Select(e => e.GetProperty("id").GetInt32())
            : text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement.GetProperty("id").GetInt32());
        Assert.Equal(Enumerable.Range(0, Rows), ids);
    }

    private sealed class WriteCountingStream : MemoryStream
    {
        public int Writes { get; private set; }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Writes++;
            return base.WriteAsync(buffer, cancellationToken);
        }
    }

    [Fact]
    public async Task Json_NonFiniteNumbers_AreTextWithAWarning()
    {
        var (text, warnings) = await WriteAsync(ExportFormat.JsonLines, new ExportOptions(), [new("x", "double", typeof(double), false)], [double.NaN], [1.5]);

        Assert.Contains("\"x\":\"NaN\"", text, StringComparison.Ordinal);
        Assert.Equal(new ExportWarningDto("x", "non_finite_number", 1, 1), Assert.Single(warnings));
    }

    [Fact]
    public async Task Insert_WritesOneStatementPerRow_WithTheLiteralsOfTheConnector()
    {
        using var stream = new MemoryStream();
        var writer = new ExportWriterFactory().Create(stream, ExportFormat.Insert, new ExportOptions(InsertTarget: "[dbo].[t]"), new NoLiterals()).Value;
        await using (writer)
        {
            await writer.BeginAsync(Columns, Ct);
            await writer.WriteRowAsync([1, "o'k"], Ct);
            await writer.WriteRowAsync([2, null], Ct);
            await writer.CompleteAsync(Ct);
        }

        Assert.Equal(
            "INSERT INTO [dbo].[t] ([id], [name]) VALUES (1, 'o''k');\nINSERT INTO [dbo].[t] ([id], [name]) VALUES (2, NULL);\n",
            Encoding.UTF8.GetString(stream.ToArray()));
    }

    [Fact]
    public async Task Xlsx_IsAWorkbook_WithTypedCells_AndDatesAsDates()
    {
        var columns = new ColumnDefinition[]
        {
            new("id", "int", typeof(int), false), new("name", "text", typeof(string), true), new("price", "decimal", typeof(decimal), false),
            new("at", "datetime", typeof(DateTime), true), new("ok", "bool", typeof(bool), false), new("f", "text", typeof(string), true),
        };
        using var stream = new MemoryStream();
        var writer = new ExportWriterFactory().Create(stream, ExportFormat.Xlsx, new ExportOptions(), new NoLiterals()).Value;
        await using (writer)
        {
            await writer.BeginAsync(columns, Ct);
            await writer.WriteRowAsync([1, "Ana & <Bia>", 10.5m, new DateTime(2026, 12, 20, 8, 30, 0), true, "=1+1"], Ct);
            await writer.WriteRowAsync([2, null, 1234567890123456789m, null, false, null], Ct);
            await writer.CompleteAsync(Ct);
            Assert.Equal(XlsxCapacity, writer.RowCapacity);
            Assert.Equal(new ExportWarningDto("price", "precision_loss", 1, 2), Assert.Single(writer.Warnings));
        }

        stream.Position = 0;
        using var zip = new System.IO.Compression.ZipArchive(stream);
        var sheetEntry = zip.Entries.Single(e => e.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal));
        using var reader = new StreamReader(sheetEntry.Open());
        var xml = await reader.ReadToEndAsync(Ct);
        Assert.Contains("Ana &amp; &lt;Bia&gt;", xml, StringComparison.Ordinal);
        Assert.Contains("<v>10.5</v>", xml, StringComparison.Ordinal);
        Assert.Contains("<v>1</v>", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<f>", xml, StringComparison.Ordinal);
        Assert.Contains("=1+1", xml, StringComparison.Ordinal);
        using var styles = new StreamReader(zip.GetEntry("xl/styles.xml")!.Open());
        Assert.Contains("yyyy-mm-dd hh:mm:ss", await styles.ReadToEndAsync(Ct), StringComparison.Ordinal);
    }

    private const long XlsxCapacity = 1_048_575;

    [Fact]
    public void Insert_WithoutATarget_IsRefused()
    {
        var result = new ExportWriterFactory().Create(new MemoryStream(), ExportFormat.Insert, new ExportOptions(), new NoLiterals());

        Assert.Equal("export.insert_target_required", result.Error!.Code);
    }

    internal sealed class NoLiterals : ISqlLiteralFormatter
    {
        public string QuoteIdentifier(string name) => "[" + name + "]";

        public string? QuoteObject(string objectId) => null;

        public string FormatLiteral(object? value, out string? warning)
        {
            warning = null;
            return value switch
            {
                null => "NULL",
                string s => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'",
                _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
            };
        }
    }
}
