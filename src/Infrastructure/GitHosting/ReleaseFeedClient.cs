using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Updates;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Infrastructure.GitHosting;

/// <summary>
/// The latest release of this project on GitHub. A fixed address, no token, no redirects and a bounded answer; only the tag is
/// read, and the page the user opens is never taken from the answer.
/// </summary>
internal sealed class ReleaseFeedClient : IReleaseFeed, IDisposable
{
    private readonly HttpClient _http;

    public ReleaseFeedClient(HttpMessageHandler handler)
    {
        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.github.com/"),
            Timeout = TimeSpan.FromSeconds(20),
            MaxResponseContentBufferSize = 1024 * 1024,
        };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MyDataAdministrator", "1.0"));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    public async Task<Result<string?>> GetLatestTagAsync(CancellationToken cancellationToken)
    {
        var failed = new Error("update.check_failed", "The latest version could not be checked.", ErrorCategory.Dependency);
        try
        {
            using var response = await _http.GetAsync(
                "repos/DiegoMendesRodrigues/My-Data-Administrator/releases/latest", cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return Result<string?>.Success(null);
            }

            if (!response.IsSuccessStatusCode)
            {
                return failed;
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("tag_name", out var tag) && tag.ValueKind == JsonValueKind.String
                    ? Result<string?>.Success(tag.GetString())
                    : failed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Result<string?>.Cancelled();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            return failed;
        }
    }

    public void Dispose() => _http.Dispose();
}
