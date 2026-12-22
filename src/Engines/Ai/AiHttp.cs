using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Ai;

/// <summary>
/// HTTP plumbing shared by the adapters (ADR-MDA-048): no redirects, bounded answers, errors that never repeat what
/// was sent or what the server wrote back.
/// </summary>
internal static class AiHttp
{
    internal const int MaxAnswerCharacters = 2 * 1024 * 1024;
    private const int MaxLineCharacters = 512 * 1024;

    internal static TimeSpan Timeout { get; } = TimeSpan.FromMinutes(5);

    /// <summary>A handler that only connects to this computer: no proxy, no redirect, and the resolved IP is checked.</summary>
    public static SocketsHttpHandler CreateLocalHandler() => new()
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectCallback = async (context, cancellationToken) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
            var loopback = addresses.Where(IPAddress.IsLoopback).ToArray();
            if (loopback.Length == 0 || loopback.Length != addresses.Length)
            {
                throw new HttpRequestException("The address does not point to this computer.");
            }

            Exception? last = null;
            foreach (var address in loopback)
            {
                var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(address, context.DnsEndPoint.Port, cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch (SocketException ex)
                {
                    socket.Dispose();
                    last = ex;
                }
            }

            throw new HttpRequestException("The server did not accept the connection.", last);
        },
    };

    /// <summary>A handler for the remote APIs: default TLS validation and system proxy, no redirect that could carry the key away.</summary>
    public static SocketsHttpHandler CreateRemoteHandler() => new()
    {
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(20),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    /// <summary>Joins the base address and a path, without doubling a <c>/v1</c> the user already typed.</summary>
    public static Uri Combine(Uri endpoint, string path)
    {
        var root = endpoint.AbsoluteUri.TrimEnd('/');
        if (path.StartsWith("v1/", StringComparison.Ordinal) && root.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            path = path[3..];
        }

        return new Uri(root + "/" + path);
    }

    public static HttpRequestMessage Json(HttpMethod method, Uri uri, object? body = null, string? bearer = null)
    {
        var request = new HttpRequestMessage(method, uri);
        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return request;
    }

    /// <summary>Sends and hands the successful response to <paramref name="read"/>, mapping every failure.</summary>
    public static async Task<Result<T>> SendAsync<T>(
        HttpClient client, HttpRequestMessage request, Func<HttpResponseMessage, CancellationToken, Task<Result<T>>> read,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            using (request)
            using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token))
            {
                return response.IsSuccessStatusCode ? await read(response, timeout.Token) : FromStatus(response);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Result<T>.Cancelled();
        }
        catch (OperationCanceledException)
        {
            return new Error("ai.timeout", "The AI server took too long to answer.", ErrorCategory.Timeout);
        }
        catch (HttpRequestException)
        {
            return new Error("ai.unreachable", "The AI server could not be reached.", ErrorCategory.Network);
        }
        catch (IOException)
        {
            return new Error("ai.unreachable", "The connection to the AI server was lost.", ErrorCategory.Network);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException)
        {
            return new Error("ai.bad_response", "The AI server answered in an unexpected format.", ErrorCategory.Provider);
        }
    }

    private static Error FromStatus(HttpResponseMessage response)
    {
        var status = (int)response.StatusCode;
        return status switch
        {
            401 => new Error("ai.authentication", "The AI server refused the key.", ErrorCategory.Authentication),
            403 => Error.Forbidden("ai.forbidden", "The AI server denied access."),
            404 => Error.NotFound("ai.not_found", "The AI server does not have this model or address."),
            429 => new Error(
                "ai.rate_limited",
                response.Headers.RetryAfter?.Delta is { } wait
                    ? $"The AI server limits requests; try again in {(int)wait.TotalSeconds} seconds."
                    : "The AI server limits requests; try again later.",
                ErrorCategory.Provider),
            _ => new Error("ai.server_error", $"The AI server answered with status {status}.", ErrorCategory.Provider),
        };
    }

    /// <summary>Reads a streamed answer line by line, refusing a line or a total above the limits.</summary>
    public static async IAsyncEnumerable<string> ReadLinesAsync(
        HttpResponseMessage response, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var buffer = new char[4096];
        var line = new StringBuilder();
        var total = 0L;
        int read;
        while ((read = await reader.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > 8L * MaxAnswerCharacters)
            {
                throw new InvalidDataException("The answer is too large.");
            }

            for (var i = 0; i < read; i++)
            {
                if (buffer[i] == '\n')
                {
                    yield return line.ToString().TrimEnd('\r');
                    line.Clear();
                }
                else if (line.Length < MaxLineCharacters)
                {
                    line.Append(buffer[i]);
                }
                else
                {
                    throw new InvalidDataException("A line of the answer is too large.");
                }
            }
        }

        if (line.Length > 0)
        {
            yield return line.ToString().TrimEnd('\r');
        }
    }

    public static async Task<IReadOnlyList<string>> ReadNamesAsync(HttpResponseMessage response, string array, string property, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        await foreach (var line in ReadLinesAsync(response, cancellationToken))
        {
            text.Append(line).Append('\n');
        }

        using var document = JsonDocument.Parse(text.ToString());
        return document.RootElement.GetProperty(array).EnumerateArray()
            .Select(e => e.GetProperty(property).GetString())
            .Where(n => !string.IsNullOrEmpty(n))
            .Select(n => n!)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Adds a piece to the answer, within the limit.</summary>
    public static void Append(StringBuilder answer, string? piece, Application.Abstractions.Ai.IAiTextSink? sink)
    {
        if (string.IsNullOrEmpty(piece))
        {
            return;
        }

        if (answer.Length + piece.Length > MaxAnswerCharacters)
        {
            throw new InvalidDataException("The answer is too large.");
        }

        answer.Append(piece);
        sink?.Append(piece);
    }
}
