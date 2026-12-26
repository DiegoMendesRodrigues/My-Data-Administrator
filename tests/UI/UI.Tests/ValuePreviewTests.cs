using System.Buffers.Binary;
using System.Text;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Presentation.ViewModels.Preview;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The value panel treats the content of the database as untrusted (ADR-MDA-078).</summary>
public sealed class ValuePreviewTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static byte[] Png(int width, int height)
    {
        var header = new byte[33];
        ((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]).CopyTo(header);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(8), 13);
        "IHDR"u8.CopyTo(header.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(20), height);
        return header;
    }

    private static ValuePreviewViewModel Show(object? value)
    {
        var preview = new ValuePreviewViewModel();
        preview.Show(value, editable: false);
        return preview;
    }

    [Theory]
    [InlineData("%PDF-1.7", ContentKind.Pdf)]
    [InlineData("GIF89a", ContentKind.Gif)]
    [InlineData("hello", ContentKind.Binary)]
    public void Content_IsRecognisedByItsBytes(string start, ContentKind kind) =>
        Assert.Equal(kind, ContentDetector.Detect(Encoding.ASCII.GetBytes(start)));

    [Fact]
    public void Picture_WithinTheLimit_IsOffered()
    {
        var preview = Show(Png(10, 20));

        Assert.True(preview.IsImage);
        Assert.NotNull(preview.ImageData);
        Assert.Equal("png", preview.SuggestedExtension);
    }

    [Fact]
    public void ImageBomb_IsRefusedByTheHeaderBeforeDecoding()
    {
        var preview = Show(Png(100_000, 100_000));

        Assert.Null(preview.ImageData);
        Assert.NotNull(preview.Notice);
    }

    [Theory]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0xFF, 0xFF })]
    [InlineData(new byte[] { 0x42, 0x4D, 0, 0, 0, 0, 0, 0, 0, 0, 0x36, 0, 0, 0, 0x28, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 })]
    public void TruncatedPicture_IsAMessageAndNotAFailure(byte[] bytes)
    {
        var preview = Show(bytes);

        Assert.Null(preview.ImageData);
        Assert.NotNull(preview.Notice);
    }

    [Fact]
    public void Xml_WithADtd_IsNotFormatted()
    {
        var preview = Show("<!DOCTYPE a [<!ENTITY b \"bbbbbbbbbb\">]><a>&b;</a>");

        Assert.False(preview.HasXml);
        Assert.True(preview.IsText);
    }

    [Fact]
    public void Json_KeepsTheDigitsAndVeryDeepTextStaysPlain()
    {
        var json = Show("{\"n\":12345678901234567890.123400}");
        Assert.True(json.IsJson);
        Assert.Contains("12345678901234567890.123400", json.PreviewText, StringComparison.Ordinal);

        var deep = Show(new string('[', 10_000) + new string(']', 10_000));
        Assert.False(deep.HasJson);
    }

    [Fact]
    public void Html_IsOnlyText() => Assert.True(Show("<html><script>alert(1)</script><br></html>").HasText);

    [Fact]
    public async Task SaveAs_WritesTheOriginalBytes()
    {
        var bytes = new byte[(2 * 1024 * 1024) + 7];
        new Random(1).NextBytes(bytes);
        var path = Path.Combine(Path.GetTempPath(), "mda-value-" + Guid.NewGuid().ToString("N") + ".bin");
        var grid = new ResultGridViewModel(1, new QueryResultPageDto([new QueryColumnDto("data", "BLOB", true)], [[bytes]], null, false))
        {
            Files = new FakeScriptFileService { NextReportPath = path },
        };
        grid.SelectedRow = grid.Rows[0];
        grid.CurrentColumn = 0;
        await grid.Preview.Loading.WaitAsync(Ct);
        try
        {
            await grid.ExportValueCommand.ExecuteAsync(null);

            Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Ct));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
