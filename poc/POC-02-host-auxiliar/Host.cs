using System.Globalization;
using System.IO.Pipes;
using DuckDB.NET.Data;

namespace Poc02;

/// <summary>Processo auxiliar: carrega a biblioteca nativa e atende UM pai, por um canal local privado.</summary>
internal static class Host
{
    private const int BatchRows = 2000;

    public static async Task<int> RunAsync(string pipeName)
    {
        // O token da sessão chega pelo stdin (canal anônimo só do pai); nunca por argumento nem ambiente.
        var token = await Console.In.ReadLineAsync().ConfigureAwait(false);
        if (string.IsNullOrEmpty(token))
        {
            return 2;
        }

        // Pai morreu (stdin fechado) => o host encerra sozinho.
        _ = Task.Run(async () =>
        {
            while (await Console.In.ReadLineAsync().ConfigureAwait(false) is not null)
            {
            }

            Environment.Exit(3);
        });

        await using var server = new NamedPipeServerStream(
            pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
            inBufferSize: 256 * 1024, outBufferSize: 256 * 1024); // buffer 0 (padrão) faz cada escrita esperar o leitor do outro lado
        await server.WaitForConnectionAsync().ConfigureAwait(false);

        var hello = await Msg.ReadAsync(server, CancellationToken.None).ConfigureAwait(false);
        if (hello is null || hello[0] != Msg.Hello || new BinaryReader(new MemoryStream(hello, 1, hello.Length - 1)).ReadString() != token)
        {
            return 4;
        }

        var write = new SemaphoreSlim(1, 1);
        async Task SendAsync(byte[] payload)
        {
            await write.WaitAsync().ConfigureAwait(false);
            try
            {
                await Msg.WriteAsync(server, payload, CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                write.Release();
            }
        }

        await SendAsync(Msg.Build(Msg.HelloOk)).ConfigureAwait(false);

        DuckDBConnection? connection = null;
#pragma warning disable S1450
        string? heldSecret = null; // só em memória: nunca em disco, log, argumento ou ambiente
#pragma warning restore S1450
        CancellationTokenSource? running = null;

        while (await Msg.ReadAsync(server, CancellationToken.None).ConfigureAwait(false) is { } frame)
        {
            var r = new BinaryReader(new MemoryStream(frame, 1, frame.Length - 1));
            switch (frame[0])
            {
                case Msg.Open:
                    heldSecret = r.ReadString();
                    connection = new DuckDBConnection("Data Source=:memory:");
                    connection.Open();
                    await SendAsync(Msg.Build(Msg.OpenOk)).ConfigureAwait(false);
                    break;
                case Msg.Ping:
                    var stamp = r.ReadInt64();
                    await SendAsync(Msg.Build(Msg.Pong, w => w.Write(stamp))).ConfigureAwait(false);
                    break;
                case Msg.Query when connection is not null && running is null:
                    var sql = r.ReadString();
                    var cts = running = new CancellationTokenSource();
                    // A consulta é liberada ANTES do quadro final: o pai pode mandar a próxima assim que o recebe.
                    _ = Task.Run(() => StreamAsync(connection, sql, cts.Token, SendAsync, () =>
                    {
                        running = null;
                        cts.Dispose();
                    }));
                    break;
                case Msg.Cancel:
                    running?.Cancel();
                    break;
                case Msg.Crash:
                    // Simula a queda de uma biblioteca nativa (violação de acesso): morte imediata, sem finalizadores.
                    Environment.FailFast("poc: simulated native crash");
                    break;
                case Msg.Hang:
                    Thread.Sleep(Timeout.Infinite);
                    break;
                default:
                    await SendAsync(Msg.Build(Msg.Error, w => { w.Write("host.protocol"); w.Write("unexpected message"); })).ConfigureAwait(false);
                    break;
            }
        }

        _ = heldSecret;
        return 0;
    }

    private static async Task StreamAsync(DuckDBConnection connection, string sql, CancellationToken ct, Func<byte[], Task> send, Action release)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            using var registration = ct.Register(() => command.Cancel());
            using var reader = command.ExecuteReader();
            var fields = reader.FieldCount;
            await send(Msg.Build(Msg.Columns, w =>
            {
                w.Write(fields);
                for (var i = 0; i < fields; i++)
                {
                    w.Write(reader.GetName(i));
                }
            })).ConfigureAwait(false);

            long total = 0;
            var batch = new List<object?[]>(BatchRows);
            while (reader.Read())
            {
                var row = new object?[fields];
                for (var i = 0; i < fields; i++)
                {
                    row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                }

                batch.Add(row);
                total++;
                if (batch.Count == BatchRows)
                {
                    await send(EncodeRows(batch)).ConfigureAwait(false);
                    batch.Clear();
                }
            }

            if (batch.Count > 0)
            {
                await send(EncodeRows(batch)).ConfigureAwait(false);
            }

            release();
            await send(Msg.Build(Msg.Done, w => w.Write(total))).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            var code = ct.IsCancellationRequested ? "cancelled" : "driver";
            var text = e.GetType().Name; // sem texto SQL nem valores
            release();
            await send(Msg.Build(Msg.Error, w => { w.Write(code); w.Write(text); })).ConfigureAwait(false);
        }
    }

    private static byte[] EncodeRows(List<object?[]> rows) => Msg.Build(Msg.Rows, w =>
    {
        w.Write(rows.Count);
        foreach (var row in rows)
        {
            foreach (var value in row)
            {
                switch (value)
                {
                    case null:
                        w.Write((byte)0);
                        break;
                    case sbyte or byte or short or ushort or int or uint or long:
                        w.Write((byte)1);
                        w.Write(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                        break;
                    case float or double:
                        w.Write((byte)2);
                        w.Write(Convert.ToDouble(value, CultureInfo.InvariantCulture));
                        break;
                    default:
                        w.Write((byte)3);
                        w.Write(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
                        break;
                }
            }
        }
    });
}
