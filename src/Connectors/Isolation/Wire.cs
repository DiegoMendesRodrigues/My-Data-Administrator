using System.Buffers.Binary;
using System.Globalization;

namespace MyDataAdministrator.Connectors.Isolation;

/// <summary>Frame kinds and the framing of the local channel (ADR-MDA-004 and ADR-MDA-039).</summary>
internal static class Wire
{
    public const int ProtocolVersion = 1;
    public const int MaxFrame = 8 * 1024 * 1024;
    public const int RowsPerBatch = 1000;
    public const int BatchBytes = 512 * 1024;

    // parent -> host
    public const byte Hello = 1, Open = 2, Close = 3, Begin = 4, Commit = 5, Rollback = 6, Exec = 7, Cancel = 8, Ping = 9;

    // host -> parent
    public const byte HelloOk = 101, Ok = 102, Fail = 103, ResultStart = 104, Rows = 105, ResultEnd = 106, Done = 107, Pong = 108, Heartbeat = 109;

    // Exec modes
    public const byte ModeReader = 1, ModeNonQuery = 2, ModeScalar = 3;

    public static async Task WriteAsync(Stream stream, byte[] payload, CancellationToken ct)
    {
        var buffer = new byte[4 + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, payload.Length);
        payload.CopyTo(buffer, 4);

        // No Flush: on Windows it becomes FlushFileBuffers and blocks until the other side has read everything (POC-02).
        await stream.WriteAsync(buffer, ct).ConfigureAwait(false);
    }

    /// <summary>Reads one frame; null when the other side closed the channel.</summary>
    public static async Task<byte[]?> ReadAsync(Stream stream, CancellationToken ct)
    {
        var header = new byte[4];
        if (!await ReadExactAsync(stream, header, ct).ConfigureAwait(false))
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is < 1 or > MaxFrame)
        {
            throw new InvalidDataException("The frame size is not valid.");
        }

        var payload = new byte[length];
        return await ReadExactAsync(stream, payload, ct).ConfigureAwait(false) ? payload : null;
    }

    public static byte[] Build(byte kind, Action<BinaryWriter>? body = null)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(kind);
        body?.Invoke(w);
        w.Flush();
        return ms.ToArray();
    }

    public static BinaryReader Body(byte[] frame) => new(new MemoryStream(frame, 1, frame.Length - 1));

    public static string Invariant(IFormattable value) => value.ToString(null, CultureInfo.InvariantCulture);

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read), ct).ConfigureAwait(false);
            if (n == 0)
            {
                return false;
            }

            read += n;
        }

        return true;
    }
}
