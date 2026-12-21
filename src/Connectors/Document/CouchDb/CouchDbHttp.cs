using System.Text;
using System.Text.Json;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>The only two request shapes of the connector: GET and the Mango <c>_find</c> POST (a read).</summary>
internal static class CouchDbHttp
{
    public static async Task<Result<JsonDocument>> GetAsync(HttpClient client, string path, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.GetAsync(path, cancellationToken).ConfigureAwait(false);
            return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CouchDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    /// <summary>POSTs a Mango query to <c>/db/_find</c>.</summary>
    public static async Task<Result<JsonDocument>> FindAsync(HttpClient client, string database, string body, CancellationToken cancellationToken)
    {
        try
        {
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(Uri.EscapeDataString(database) + "/_find", content, cancellationToken).ConfigureAwait(false);
            return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CouchDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    private static async Task<Result<JsonDocument>> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string? reason = null;
            try
            {
                using var error = JsonDocument.Parse(text);
                reason = error.RootElement.TryGetProperty("reason", out var r) ? r.GetString() : null;
            }
            catch (JsonException)
            {
                // The body was not JSON; the status is enough.
            }

            return CouchDbErrors.FromStatus(response.StatusCode, reason);
        }

        return JsonDocument.Parse(text);
    }
}
