using System.Buffers;
using System.Net.Http.Headers;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>The request shapes of the connector: management GETs and the query service POST with <c>readonly: true</c>.</summary>
internal static class CouchbaseHttp
{
    /// <summary>Code of the query service for a request that passed its time limit.</summary>
    private const int TimeoutCode = 1080;

    public static async Task<Result<JsonDocument>> GetAsync(HttpClient client, string path, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.GetAsync(path, cancellationToken).ConfigureAwait(false);
            return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CouchbaseErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    /// <summary>Runs a statement on the query service. The server itself refuses anything that writes (<c>readonly</c>).</summary>
    public static async Task<Result<JsonDocument>> QueryAsync(
        HttpClient client, string statement, IReadOnlyDictionary<string, object?> parameters, int? timeoutSeconds, CancellationToken cancellationToken)
    {
        try
        {
            using var content = Body(statement, parameters, readOnly: true, timeoutSeconds);
            using var response = await client.PostAsync("query/service", content, cancellationToken).ConfigureAwait(false);
            return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CouchbaseErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    /// <summary>Sends one management write once; only a clear refusal is a known failure.</summary>
    public static async Task<Result<Unit>> WriteAsync(
        HttpClient management, HttpMethod method, string path, IReadOnlyList<KeyValuePair<string, string>>? form, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (form is not null)
            {
                request.Content = new FormUrlEncodedContent(form);
            }

            using var response = await management.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return Unit.Value;
            }

            var status = (int)response.StatusCode;
            if (status is < 400 or >= 500 || response.StatusCode == System.Net.HttpStatusCode.RequestTimeout)
            {
                return ItemEditErrors.ResultUnknown;
            }

            var refused = await ReadAsync(response, cancellationToken).ConfigureAwait(false);
            return ItemEditErrors.Rejected(refused.Error?.Message ?? status.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }
    }

    /// <summary>Runs one SQL++ write once and returns how many rows its <c>RETURNING</c> clause gave.</summary>
    public static async Task<Result<int>> WriteAsync(
        HttpClient query, string statement, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken)
    {
        try
        {
            using var content = Body(statement, parameters, readOnly: false, null);
            using var response = await query.PostAsync("query/service", content, cancellationToken).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            {
                var first = errors[0];
                if (response.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable
                    || (first.TryGetProperty("code", out var number) && number.TryGetInt32(out var code) && code == TimeoutCode))
                {
                    return ItemEditErrors.ResultUnknown;
                }

                var message = first.TryGetProperty("msg", out var msg) ? msg.GetString() : null;
                return ItemEditErrors.Rejected(ErrorText.Limit(message));
            }

            if (!response.IsSuccessStatusCode || !root.TryGetProperty("status", out var state) || state.GetString() != "success")
            {
                return ItemEditErrors.ResultUnknown;
            }

            return root.TryGetProperty("results", out var results) ? results.GetArrayLength() : 0;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }
    }

    private static ReadOnlyMemoryContent Body(string statement, IReadOnlyDictionary<string, object?> parameters, bool readOnly, int? timeoutSeconds)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("statement", statement);
            json.WriteBoolean("readonly", readOnly);

            // Index scans see what was just written (the default would not wait for the index to catch up).
            json.WriteString("scan_consistency", "request_plus");
            if (timeoutSeconds is > 0)
            {
                json.WriteString("timeout", $"{timeoutSeconds}s");
            }

            foreach (var (name, value) in parameters)
            {
                json.WritePropertyName("$" + name);
                JsonSerializer.Serialize(json, value);
            }

            json.WriteEndObject();
        }

        return new ReadOnlyMemoryContent(buffer.WrittenMemory)
        {
            Headers = { ContentType = new MediaTypeHeaderValue("application/json", "utf-8") },
        };
    }

    private static async Task<Result<JsonDocument>> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        string? message = null;
        JsonDocument? document = null;
        try
        {
            document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("errors", out var errors)
                && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            {
                message = errors[0].TryGetProperty("msg", out var msg) ? msg.GetString() : null;
                if (errors[0].TryGetProperty("code", out var number) && number.TryGetInt32(out var code) && code == TimeoutCode)
                {
                    document.Dispose();
                    return CouchbaseErrors.FromStatus(System.Net.HttpStatusCode.RequestTimeout, message);
                }

                if (response.IsSuccessStatusCode)
                {
                    document.Dispose();
                    return CouchbaseErrors.FromStatus(System.Net.HttpStatusCode.BadRequest, message);
                }
            }
        }
        catch (JsonException)
        {
            // The body was not JSON (the management service answers some errors as text); the status is enough.
        }

        if (!response.IsSuccessStatusCode)
        {
            document?.Dispose();
            return CouchbaseErrors.FromStatus(response.StatusCode, message ?? (text.Length > 200 ? text[..200] : text));
        }

        return document ?? JsonDocument.Parse("null");
    }
}
