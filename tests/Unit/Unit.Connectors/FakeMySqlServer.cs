using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>
/// Enough of the MySQL protocol, on a loopback port, to run the real driver. It may behave as the proxies in front of hosted
/// servers: the answers to commands sent together are numbered as one exchange, which the driver refuses ("Packet received
/// out-of-order") and closes the connection.
/// </summary>
internal sealed class FakeMySqlServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;
    private readonly List<string> _commands = [];

    public FakeMySqlServer()
    {
        _listener.Start();
        _accepting = AcceptAsync();
    }

    /// <summary>Numbers the answers wrongly when the client sends two commands at once.</summary>
    public bool ConfusedByPipelining { get; init; }

    /// <summary>Decides, for each command, whether the server drops the connection instead of answering it.</summary>
    public Func<string, bool> DropsOn { get; set; } = _ => false;

    /// <summary>Address of the server.</summary>
    public string Endpoint => $"127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

    /// <summary>Connections accepted so far.</summary>
    public int Connections { get; private set; }

    /// <summary>Commands received, in order.</summary>
    public IReadOnlyList<string> Commands
    {
        get
        {
            lock (_commands)
            {
                return [.. _commands];
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _accepting;
        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        var clients = new List<Task>();
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                Connections++;
                clients.Add(ServeAsync(client));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }

        await Task.WhenAll(clients);
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var owned = client;
        try
        {
            var stream = client.GetStream();
            await SendAsync(stream, 0, Greeting());
            _ = await ReadAsync(stream);
            await SendAsync(stream, 2, Ok);
            while (await ReadAsync(stream) is { } packet)
            {
                if (packet[0] == 0x01)
                {
                    return;
                }

                var text = packet[0] == 0x03 ? Encoding.UTF8.GetString(packet, 1, packet.Length - 1) : $"command {packet[0]}";
                lock (_commands)
                {
                    _commands.Add(text);
                }

                // Gives a pipelined command time to arrive.
                await Task.Delay(20, _stop.Token);
                if (DropsOn(text))
                {
                    return;
                }

                if (text.Contains("VERSION()", StringComparison.Ordinal))
                {
                    await SendRowAsync(stream, "shop", "10.11.6-MariaDB");
                }
                else if (text.StartsWith("SELECT", StringComparison.Ordinal))
                {
                    await SendRowAsync(stream, "1");
                }
                else
                {
                    await SendAsync(stream, (byte)(ConfusedByPipelining && client.Available > 0 ? 2 : 1), Ok);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException)
        {
        }
    }

    private static readonly byte[] Ok = [0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00];

    private static readonly byte[] Eof = [0xFE, 0x00, 0x00, 0x02, 0x00];

    private static byte[] Greeting()
    {
        // LONG_PASSWORD, FOUND_ROWS, LONG_FLAG, CONNECT_WITH_DB, PROTOCOL_41, TRANSACTIONS, SECURE_CONNECTION,
        // MULTI_STATEMENTS, MULTI_RESULTS, PS_MULTI_RESULTS, PLUGIN_AUTH.
        const uint capabilities = 0x1 | 0x2 | 0x4 | 0x8 | 0x200 | 0x2000 | 0x8000 | 0x10000 | 0x20000 | 0x40000 | 0x80000;
        var bytes = new List<byte> { 10 };
        bytes.AddRange("5.5.5-10.11.6-MariaDB\0"u8.ToArray());
        bytes.AddRange([1, 0, 0, 0]);
        bytes.AddRange("abcdefgh\0"u8.ToArray());
        bytes.AddRange([(byte)(capabilities & 0xFF), (byte)((capabilities >> 8) & 0xFF), 45, 2, 0, (byte)((capabilities >> 16) & 0xFF), (byte)(capabilities >> 24), 21]);
        bytes.AddRange(new byte[10]);
        bytes.AddRange("ijklmnopqrst\0"u8.ToArray());
        bytes.AddRange("mysql_native_password\0"u8.ToArray());
        return [.. bytes];
    }

    private static async Task SendRowAsync(NetworkStream stream, params string[] values)
    {
        byte sequence = 1;
        await SendAsync(stream, sequence++, [(byte)values.Length]);
        foreach (var _ in values)
        {
            await SendAsync(stream, sequence++, [3, .. "def"u8, 0, 0, 0, 1, .. "c"u8, 0, 12, 45, 0, 0, 1, 0, 0, 253, 0, 0, 0, 0, 0]);
        }

        await SendAsync(stream, sequence++, Eof);
        await SendAsync(stream, sequence++, [.. values.SelectMany(v => new[] { (byte)v.Length }.Concat(Encoding.UTF8.GetBytes(v)))]);
        await SendAsync(stream, sequence, Eof);
    }

    private static async Task SendAsync(NetworkStream stream, byte sequence, byte[] payload)
    {
        var packet = new byte[payload.Length + 4];
        BinaryPrimitives.WriteInt32LittleEndian(packet, payload.Length);
        packet[3] = sequence;
        payload.CopyTo(packet, 4);
        await stream.WriteAsync(packet);
    }

    private async Task<byte[]?> ReadAsync(NetworkStream stream)
    {
        var header = new byte[4];
        if (await stream.ReadAtLeastAsync(header, 4, throwOnEndOfStream: false, _stop.Token) < 4)
        {
            return null;
        }

        var payload = new byte[header[0] | (header[1] << 8) | (header[2] << 16)];
        await stream.ReadExactlyAsync(payload, _stop.Token);
        return payload;
    }
}
