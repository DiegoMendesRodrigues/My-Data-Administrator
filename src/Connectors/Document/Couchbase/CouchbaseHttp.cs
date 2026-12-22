using System.Text;
using System.Text.Json;
using MyDataAdministrator.BuildingBlocks;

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
            using var stream = new MemoryStream();
            using (var json = new Utf8JsonWriter(stream))
            {
                json.WriteStartObject();
                json.WriteString("statement", statement);
                json.WriteBoolean("readonly", true);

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

            using var content = new StringContent(Encoding.UTF8.GetString(stream.ToArray()), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync("query/service", content, cancellationToken).ConfigureAwait(false);
            return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CouchbaseErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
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
