using System.Buffers.Binary;

namespace MyDataAdministrator.Presentation.ViewModels.Preview;

/// <summary>What the first bytes of a value say it is (ADR-MDA-078). Never decided by the column or file name.</summary>
public enum ContentKind
{
    /// <summary>Unknown bytes.</summary>
    Binary,

    /// <summary>PNG image.</summary>
    Png,

    /// <summary>JPEG image.</summary>
    Jpeg,

    /// <summary>GIF image.</summary>
    Gif,

    /// <summary>BMP image.</summary>
    Bmp,

    /// <summary>WebP image.</summary>
    WebP,

    /// <summary>PDF document.</summary>
    Pdf,

    /// <summary>Office Open XML (zip with Word, Excel or PowerPoint parts) or the old OLE Office format.</summary>
    Office,

    /// <summary>A zip archive that is not an Office document.</summary>
    Zip,
}

/// <summary>Size in pixels read from the header of an image, without decoding it.</summary>
public readonly record struct ImageSize(int Width, int Height)
{
    /// <summary>Total of pixels.</summary>
    public long Pixels => (long)Width * Height;
}

/// <summary>Signatures and image headers of values that are not trusted: every read is checked against the length.</summary>
public static class ContentDetector
{
    /// <summary>Largest value shown; above it only saving is offered.</summary>
    public const int MaxDisplayBytes = 20 * 1024 * 1024;

    /// <summary>Largest image decoded.</summary>
    public const long MaxPixels = 50_000_000;

    /// <summary>Identifies <paramref name="data"/> by its first bytes.</summary>
    public static ContentKind Detect(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return ContentKind.Png;
        }

        if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return ContentKind.Jpeg;
        }

        if (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8))
        {
            return ContentKind.Gif;
        }

        // "BM" alone is two letters of ordinary text: the size of the header that follows must be a known one.
        if (data.Length >= 26 && data.StartsWith("BM"u8) && BinaryPrimitives.ReadUInt32LittleEndian(data[14..]) is 12 or 40 or 52 or 56 or 108 or 124)
        {
            return ContentKind.Bmp;
        }

        if (data.Length >= 16 && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8))
        {
            return ContentKind.WebP;
        }

        if (data.StartsWith("%PDF-"u8))
        {
            return ContentKind.Pdf;
        }

        if (data.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]))
        {
            return ContentKind.Office;
        }

        if (data.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x03, 0x04]))
        {
            // The names of the first entries are in clear text near the start of an Office document.
            var head = data[..Math.Min(data.Length, 4096)];
            return head.IndexOf("[Content_Types].xml"u8) >= 0 || head.IndexOf("word/"u8) >= 0 || head.IndexOf("xl/"u8) >= 0 || head.IndexOf("ppt/"u8) >= 0
                ? ContentKind.Office
                : ContentKind.Zip;
        }

        return ContentKind.Binary;
    }

    /// <summary>Whether the kind can be drawn.</summary>
    public static bool IsImage(ContentKind kind) => kind is ContentKind.Png or ContentKind.Jpeg or ContentKind.Gif or ContentKind.Bmp or ContentKind.WebP;

    /// <summary>The usual extension of a saved file, without the dot.</summary>
    public static string Extension(ContentKind kind) => kind switch
    {
        ContentKind.Png => "png",
        ContentKind.Jpeg => "jpg",
        ContentKind.Gif => "gif",
        ContentKind.Bmp => "bmp",
        ContentKind.WebP => "webp",
        ContentKind.Pdf => "pdf",
        ContentKind.Zip => "zip",
        ContentKind.Office => "bin",
        _ => "bin",
    };

    /// <summary>
    /// The size in the header of an image, or <c>null</c> when the header is cut or wrong: such a value is never given to the
    /// decoder.
    /// </summary>
    public static ImageSize? ReadImageSize(ReadOnlySpan<byte> data)
    {
        var size = Detect(data) switch
        {
            ContentKind.Png => data.Length >= 24 && data[12..].StartsWith("IHDR"u8)
                ? new ImageSize(Int32Big(data[16..]), Int32Big(data[20..]))
                : (ImageSize?)null,
            ContentKind.Gif => data.Length >= 10
                ? new ImageSize(BinaryPrimitives.ReadUInt16LittleEndian(data[6..]), BinaryPrimitives.ReadUInt16LittleEndian(data[8..]))
                : null,
            ContentKind.Bmp => BmpSize(data),
            ContentKind.Jpeg => JpegSize(data),
            ContentKind.WebP => WebPSize(data),
            _ => null,
        };
        return size is { Width: > 0, Height: > 0 } ? size : null;
    }

    private static int Int32Big(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadInt32BigEndian(data);

    private static ImageSize? BmpSize(ReadOnlySpan<byte> data)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(data[14..]) == 12)
        {
            return new ImageSize(BinaryPrimitives.ReadUInt16LittleEndian(data[18..]), BinaryPrimitives.ReadUInt16LittleEndian(data[20..]));
        }

        var height = BinaryPrimitives.ReadInt32LittleEndian(data[22..]);

        // A negative height means the rows go from top to bottom.
        return height == int.MinValue ? null : new ImageSize(BinaryPrimitives.ReadInt32LittleEndian(data[18..]), Math.Abs(height));
    }

    private static ImageSize? JpegSize(ReadOnlySpan<byte> data)
    {
        var position = 2;
        while (position + 4 <= data.Length)
        {
            if (data[position] != 0xFF)
            {
                return null;
            }

            var marker = data[position + 1];
            if (marker == 0xFF)
            {
                position++;
                continue;
            }

            if (marker is 0x01 or (>= 0xD0 and <= 0xD9))
            {
                position += 2;
                continue;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 2)..]);
            if (length < 2)
            {
                return null;
            }

            // Start of frame: C0 to CF, except the Huffman tables, the extension and the arithmetic coding conditioning.
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return position + 9 <= data.Length
                    ? new ImageSize(BinaryPrimitives.ReadUInt16BigEndian(data[(position + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(data[(position + 5)..]))
                    : null;
            }

            position += 2 + length;
        }

        return null;
    }

    private static ImageSize? WebPSize(ReadOnlySpan<byte> data)
    {
        if (data.Length < 30)
        {
            return null;
        }

        var chunk = data[12..16];
        if (chunk.SequenceEqual("VP8X"u8))
        {
            return new ImageSize(1 + Int24(data[24..]), 1 + Int24(data[27..]));
        }

        if (chunk.SequenceEqual("VP8 "u8))
        {
            return data[23] == 0x9D && data[24] == 0x01 && data[25] == 0x2A
                ? new ImageSize(BinaryPrimitives.ReadUInt16LittleEndian(data[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(data[28..]) & 0x3FFF)
                : null;
        }

        if (chunk.SequenceEqual("VP8L"u8) && data[20] == 0x2F)
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[21..]);
            return new ImageSize((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }

        return null;
    }

    private static int Int24(ReadOnlySpan<byte> data) => data[0] | (data[1] << 8) | (data[2] << 16);
}
