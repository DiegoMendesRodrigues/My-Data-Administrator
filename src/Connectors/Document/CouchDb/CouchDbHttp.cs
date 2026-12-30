using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>
/// The requests of the connector: GET, the Mango <c>_find</c> POST (a read) and <see cref="WriteAsync"/>, which only the editor
/// and the container administration call (an architecture test checks it).
/// </summary>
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

    /// <summary>Sends one write once; after it leaves, anything but a clear refusal leaves the result unknown.</summary>
    public static async Task<Result<Unit>> WriteAsync(
        HttpClient client, HttpMethod method, string path, string? body, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null)
            {
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            }

            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return Unit.Value;
            }

            var status = (int)response.StatusCode;
            if (status is < 400 or >= 500 || response.StatusCode == System.Net.HttpStatusCode.RequestTimeout)
            {
                return ItemEditErrors.ResultUnknown;
            }

            if (response.StatusCode == System.Net.HttpStatusCode.Conflict)
            {
                return ItemEditErrors.Conflict;
            }

            var refused = await ReadAsync(response, cancellationToken).ConfigureAwait(false);
            return ItemEditErrors.Rejected(refused.Error?.Message ?? status.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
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
