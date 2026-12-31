using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Updates;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Infrastructure.GitHosting;

/// <summary>
/// The current version of this project, as its website publishes it. A fixed address, no token, no redirects and a bounded
/// answer; only the version is read, and the page the user opens is never taken from the answer.
/// </summary>
internal sealed partial class ReleaseFeedClient : IReleaseFeed, IDisposable
{
    private readonly HttpClient _http;

    public ReleaseFeedClient(HttpMessageHandler handler)
    {
        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://mydataadministrator.aplicativoia.online/"),
            Timeout = TimeSpan.FromSeconds(20),
            MaxResponseContentBufferSize = 64 * 1024,
        };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MyDataAdministrator", "1.0"));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public async Task<Result<string>> GetLatestVersionAsync(CancellationToken cancellationToken)
    {
        var failed = new Error("update.check_failed", "The latest version could not be checked.", ErrorCategory.Dependency);
        try
        {
            using var response = await _http.GetAsync("version.php", cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return failed;
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.String
                && version.GetString() is { } text && VersionText().IsMatch(text)
                    ? Result<string>.Success(text)
                    : failed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Result<string>.Cancelled();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            return failed;
        }
    }

    public void Dispose() => _http.Dispose();

    // The text is shown in the status bar: only what a version looks like.
    [GeneratedRegex(@"\A[0-9A-Za-z][0-9A-Za-z.+-]{0,31}\z")]
    private static partial Regex VersionText();
}
