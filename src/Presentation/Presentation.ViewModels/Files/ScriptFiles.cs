using System.Text;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Presentation.ViewModels.Files;

/// <summary>How a script file is encoded; kept so saving writes back what was read.</summary>
public enum ScriptEncodingKind
{
    /// <summary>UTF-8 without a byte order mark (the default).</summary>
    Utf8,

    /// <summary>UTF-8 with a byte order mark.</summary>
    Utf8Bom,

    /// <summary>Latin-1, used when the file is not valid UTF-8.</summary>
    Latin1,
}

/// <summary>Encoding and line ending of a script file.</summary>
/// <param name="Kind">The encoding.</param>
/// <param name="NewLine">The line ending (<c>\n</c> or <c>\r\n</c>).</param>
public sealed record ScriptEncoding(ScriptEncodingKind Kind, string NewLine)
{
    /// <summary>UTF-8 without BOM and the line ending of the platform: what a new file gets.</summary>
    public static ScriptEncoding Default { get; } = new(ScriptEncodingKind.Utf8, Environment.NewLine);
}

/// <summary>A script read from disk.</summary>
/// <param name="Path">Full path.</param>
/// <param name="Text">The text.</param>
/// <param name="Encoding">How to write it back.</param>
/// <param name="FellBackToLatin1">True when the bytes were not valid UTF-8 and were read as Latin-1.</param>
public sealed record ScriptFileContent(string Path, string Text, ScriptEncoding Encoding, bool FellBackToLatin1)
{
    /// <summary>What the file was like when read, to notice a change made outside the application.</summary>
    public string? Stamp { get; init; }
}

/// <summary>The file and format the user picked for an export.</summary>
/// <param name="Path">Full path.</param>
/// <param name="Format">Format, from the file type the user chose.</param>
public sealed record ExportFileChoice(string Path, MyDataAdministrator.Application.Contracts.Export.ExportFormat Format);

/// <summary>Reads and writes script files and asks the user for paths (RF-MDA-020).</summary>
public interface IScriptFileService
{
    /// <summary>Asks for a script to open; <c>null</c> when the user gives up.</summary>
    Task<string?> PickOpenPathAsync(CancellationToken cancellationToken);

    /// <summary>Asks for the file whose content replaces a binary value; <c>null</c> when the user gives up.</summary>
    Task<string?> PickValueFileAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    /// <summary>Asks where to save; <c>null</c> when the user gives up.</summary>
    Task<string?> PickSavePathAsync(string suggestedName, CancellationToken cancellationToken);

    /// <summary>Asks where to export and in which format; <c>null</c> when the user gives up. The dialog asks before replacing a file.</summary>
    Task<ExportFileChoice?> PickExportFileAsync(string suggestedName, CancellationToken cancellationToken);

    /// <summary>Asks for a file to import; <c>null</c> when the user gives up.</summary>
    Task<string?> PickImportFileAsync(CancellationToken cancellationToken);

    /// <summary>Asks where to save a report with this extension; <c>null</c> when the user gives up.</summary>
    Task<string?> PickReportFileAsync(string suggestedName, string extension, CancellationToken cancellationToken);

    /// <summary>Reads a script.</summary>
    Task<Result<ScriptFileContent>> ReadAsync(string path, CancellationToken cancellationToken);

    /// <summary>Writes a script, replacing the file.</summary>
    Task<Result<Unit>> WriteAsync(string path, string text, ScriptEncoding encoding, CancellationToken cancellationToken);
}

/// <summary>
/// Bytes to text and back: UTF-8 by default, the BOM and the dominant line ending are kept, and a file that is
/// not valid UTF-8 is read as Latin-1 (and the caller warns the user).
/// </summary>
public static class ScriptFileCodec
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Decodes a file.</summary>
    public static (string Text, ScriptEncoding Encoding, bool FellBack) Decode(ReadOnlySpan<byte> bytes)
    {
        var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var body = hasBom ? bytes[3..] : bytes;
        string text;
        ScriptEncodingKind kind;
        var fellBack = false;
        try
        {
            text = StrictUtf8.GetString(body);
            kind = hasBom ? ScriptEncodingKind.Utf8Bom : ScriptEncodingKind.Utf8;
        }
        catch (DecoderFallbackException)
        {
            text = Encoding.Latin1.GetString(body);
            kind = ScriptEncodingKind.Latin1;
            fellBack = true;
        }

        return (text, new ScriptEncoding(kind, DetectNewLine(text)), fellBack);
    }

    /// <summary>Encodes text with the encoding and line ending of the file; every line break becomes that line ending.</summary>
    public static byte[] Encode(string text, ScriptEncoding encoding)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (encoding.NewLine != "\n")
        {
            normalized = normalized.Replace("\n", encoding.NewLine, StringComparison.Ordinal);
        }

        return encoding.Kind switch
        {
            ScriptEncodingKind.Latin1 => Encoding.Latin1.GetBytes(normalized),
            ScriptEncodingKind.Utf8Bom => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(normalized)],
            _ => Encoding.UTF8.GetBytes(normalized),
        };
    }

    /// <summary>The line ending that appears most; the platform's when there is none.</summary>
    public static string DetectNewLine(string text)
    {
        var crlf = 0;
        var lf = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n')
            {
                continue;
            }

            if (i > 0 && text[i - 1] == '\r')
            {
                crlf++;
            }
            else
            {
                lf++;
            }
        }

        return crlf == 0 && lf == 0 ? Environment.NewLine : crlf > lf ? "\r\n" : "\n";
    }
}

/// <summary>Disk access for scripts; the file dialogs live in the Avalonia layer.</summary>
public static class ScriptFileStore
{
    /// <summary>The largest file opened in the editor.</summary>
    public const long MaxBytes = 64L * 1024 * 1024;

    /// <summary>Changes whenever the file changes; null when it cannot be read.</summary>
    public static string? Stamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{info.LastWriteTimeUtc.Ticks}:{info.Length}") : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Reads and decodes a file.</summary>
    public static async Task<Result<ScriptFileContent>> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var stamp = Stamp(path);
            if (new FileInfo(path) is { Exists: true, Length: > MaxBytes })
            {
                return new Error("project.file_too_large", "The file is too large.", ErrorCategory.Validation);
            }

            var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
            var (text, encoding, fellBack) = ScriptFileCodec.Decode(bytes);
            return new ScriptFileContent(Path.GetFullPath(path), text, encoding, fellBack) { Stamp = stamp };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return new Error("script.read_failed", ex.Message, ErrorCategory.LocalStorage);
        }
    }

    /// <summary>Encodes and writes a file: to a temporary file first, so a failure never leaves half a script.</summary>
    public static async Task<Result<Unit>> WriteAsync(string path, string text, ScriptEncoding encoding, CancellationToken cancellationToken)
    {
        try
        {
            var full = Path.GetFullPath(path);
            using var file = new AtomicFile(full);
            await File.WriteAllBytesAsync(file.TemporaryPath, ScriptFileCodec.Encode(text, encoding), cancellationToken);
            file.Commit();
            return Result.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return new Error("script.write_failed", ex.Message, ErrorCategory.LocalStorage);
        }
    }
}
