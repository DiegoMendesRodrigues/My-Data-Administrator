using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;

namespace MyDataAdministrator.Presentation.ViewModels.Preview;

/// <summary>Formatted views of values that are not trusted (ADR-MDA-078). Formatting never changes what is stored.</summary>
public static class TextFormats
{
    /// <summary>Longest text formatted or shown in a read-only view.</summary>
    public const int MaxTextLength = 2 * 1024 * 1024;

    /// <summary>Bytes shown in hexadecimal.</summary>
    public const int MaxHexBytes = 64 * 1024;

    private const int MaxXmlDepth = 128;

    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The text of UTF-8 bytes, or <c>null</c> when they are not text.</summary>
    public static string? Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length > MaxTextLength)
        {
            return null;
        }

        try
        {
            var bom = data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0;
            var text = Strict.GetString(data[bom..]);
            return text.Contains('\0') ? null : text;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// Indented JSON with the digits and the order of the keys as written, or <c>null</c> when the text is not a JSON object or
    /// array (or is nested deeper than 64 levels).
    /// </summary>
    public static string? Json(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaxTextLength || text.AsSpan().TrimStart() is not ['{' or '[', ..])
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var buffer = new ArrayBufferWriter<byte>(text.Length);
            using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            {
                // WriteTo copies the raw text of each number, so no digit is lost.
                document.RootElement.WriteTo(writer);
            }

            return Encoding.UTF8.GetString(buffer.WrittenSpan);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Indented XML, or <c>null</c> when the text is not XML. DTD and external references are refused.</summary>
    public static string? Xml(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaxTextLength || text.AsSpan().TrimStart() is not ['<', ..])
        {
            return null;
        }

        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = true };
            using var source = new StringReader(text);
            using var reader = XmlReader.Create(source, settings);
            var result = new StringBuilder(text.Length + 128);
            using (var writer = XmlWriter.Create(result, new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true }))
            {
                while (!reader.EOF)
                {
                    if (reader.NodeType == XmlNodeType.None && !reader.Read())
                    {
                        break;
                    }

                    if (reader.Depth > MaxXmlDepth || result.Length > MaxTextLength * 2)
                    {
                        return null;
                    }

                    Copy(reader, writer);
                    reader.Read();
                }
            }

            return result.ToString();
        }
        catch (Exception ex) when (ex is XmlException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Offset, hexadecimal and printable characters, sixteen bytes a line.</summary>
    public static string Hex(ReadOnlySpan<byte> data)
    {
        var shown = data[..Math.Min(data.Length, MaxHexBytes)];
        var result = new StringBuilder(shown.Length * 5);
        for (var line = 0; line < shown.Length; line += 16)
        {
            var row = shown[line..Math.Min(line + 16, shown.Length)];
            result.Append(CultureInfo.InvariantCulture, $"{line:X8}  ");
            for (var i = 0; i < 16; i++)
            {
                if (i < row.Length)
                {
                    result.Append(CultureInfo.InvariantCulture, $"{row[i]:X2} ");
                }
                else
                {
                    result.Append("   ");
                }
            }

            result.Append(' ');
            foreach (var b in row)
            {
                result.Append(b is >= 32 and < 127 ? (char)b : '.');
            }

            result.Append('\n');
        }

        if (data.Length > shown.Length)
        {
            result.Append('…');
        }

        return result.ToString();
    }

    // XmlWriter.WriteNode would recurse into the whole document at once; copying node by node keeps the depth check.
    private static void Copy(XmlReader reader, XmlWriter writer)
    {
        switch (reader.NodeType)
        {
            case XmlNodeType.Element:
                writer.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
                writer.WriteAttributes(reader, false);
                if (reader.IsEmptyElement)
                {
                    writer.WriteEndElement();
                }

                break;
            case XmlNodeType.EndElement:
                writer.WriteFullEndElement();
                break;
            case XmlNodeType.Text:
                writer.WriteString(reader.Value);
                break;
            case XmlNodeType.CDATA:
                writer.WriteCData(reader.Value);
                break;
            case XmlNodeType.Comment:
                writer.WriteComment(reader.Value);
                break;
            case XmlNodeType.ProcessingInstruction:
                writer.WriteProcessingInstruction(reader.Name, reader.Value);
                break;
            case XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
                writer.WriteWhitespace(reader.Value);
                break;
        }
    }
}
