using System.Buffers.Binary;

namespace Poc02;

/// <summary>Mensagens do protocolo: quadro = int32 LE com o tamanho + carga (primeiro byte é o tipo).</summary>
internal static class Msg
{
    // pai -> host
    public const byte Hello = 1, Open = 2, Query = 3, Cancel = 4, Ping = 5, Crash = 6, Hang = 7;

    // host -> pai
    public const byte HelloOk = 101, OpenOk = 102, Columns = 103, Rows = 104, Done = 105, Error = 106, Pong = 107;

    public const int MaxFrame = 8 * 1024 * 1024;

    public static async Task WriteAsync(Stream stream, byte[] payload, CancellationToken ct)
    {
        var buffer = new byte[4 + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, payload.Length);
        payload.CopyTo(buffer, 4);
        // Sem Flush: no Windows ele vira FlushFileBuffers e bloqueia até o outro lado ler tudo (um host travado travaria o pai).
        await stream.WriteAsync(buffer, ct).ConfigureAwait(false);
    }

    /// <summary>Lê um quadro; null quando o outro lado fechou o canal.</summary>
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
            throw new InvalidDataException("frame size");
        }

        var payload = new byte[length];
        return await ReadExactAsync(stream, payload, ct).ConfigureAwait(false) ? payload : null;
    }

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

    public static byte[] Build(byte kind, Action<BinaryWriter>? body = null)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(kind);
        body?.Invoke(w);
        w.Flush();
        return ms.ToArray();
    }
}
