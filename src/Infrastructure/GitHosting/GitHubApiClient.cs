using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.GitHosting;
using MyDataAdministrator.Application.Contracts.GitHosting;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Infrastructure.GitHosting;

/// <summary>
/// GitHub.com over its REST API (ADR-MDA-105). The host is fixed, redirects are not followed (they would carry the token
/// away), answers are bounded, a change is sent once and errors never repeat what was sent or received.
/// </summary>
internal sealed class GitHubApiClient : IGitHostingClient, IDisposable
{
    internal const int PageSize = 100;
    internal const int MaxPages = 20;
    private const int MaxAnswerBytes = 5 * 1024 * 1024;

    private readonly HttpClient _http;

    public GitHubApiClient(HttpMessageHandler handler)
    {
        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.github.com/"),
            Timeout = TimeSpan.FromSeconds(60),
            MaxResponseContentBufferSize = MaxAnswerBytes,
        };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MyDataAdministrator", "1.0"));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        _http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2026-03-10");
    }

    /// <summary>Default TLS validation and the proxy of the system; no redirects and no cookies.</summary>
    internal static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(20),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    public void Dispose() => _http.Dispose();

    public Task<Result<string>> GetLoginAsync(ReadOnlyMemory<char> token, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Get, "user", token, null, root => Text(root, "login") is { Length: > 0 } login ? login : throw new InvalidDataException(), cancellationToken);

    public async Task<Result<HostedRepositoryListDto>> ListAsync(ReadOnlyMemory<char> token, CancellationToken cancellationToken)
    {
        var all = new List<HostedRepositoryDto>();
        for (var page = 1; page <= MaxPages; page++)
        {
            var read = await SendAsync(
                HttpMethod.Get,
                $"user/repos?affiliation=owner,collaborator,organization_member&sort=full_name&per_page={PageSize}&page={page}",
                token,
                null,
                root => (Count: root.GetArrayLength(), Items: root.EnumerateArray().Select(Parse).OfType<HostedRepositoryDto>().ToList()),
                cancellationToken).ConfigureAwait(false);
            if (read.IsCancelled)
            {
                return Result<HostedRepositoryListDto>.Cancelled();
            }

            if (read.IsFailure)
            {
                return read.Error!;
            }

            all.AddRange(read.Value.Items);
            if (read.Value.Count < PageSize)
            {
                return new HostedRepositoryListDto(all, Truncated: false);
            }
        }

        return new HostedRepositoryListDto(all, Truncated: true);
    }

    public Task<Result<HostedRepositoryDto>> CreateAsync(
        ReadOnlyMemory<char> token, string? organization, string name, string description, bool isPrivate, CancellationToken cancellationToken) =>
        SendAsync(
            HttpMethod.Post,
            organization is null ? "user/repos" : $"orgs/{Uri.EscapeDataString(organization)}/repos",
            token,
            new Dictionary<string, object> { ["name"] = name, ["description"] = description, ["private"] = isPrivate },
            Required,
            cancellationToken);

    public Task<Result<HostedRepositoryDto>> UpdateAsync(
        ReadOnlyMemory<char> token, string fullName, HostedRepositoryPatch patch, CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, object>();
        Add("name", patch.Name);
        Add("description", patch.Description);
        Add("default_branch", patch.DefaultBranch);
        Add("private", patch.IsPrivate);
        Add("archived", patch.IsArchived);
        return SendAsync(HttpMethod.Patch, Path(fullName), token, body, Required, cancellationToken);

        void Add(string key, object? value)
        {
            if (value is not null)
            {
                body[key] = value;
            }
        }
    }

    public async Task<Result<Unit>> DeleteAsync(ReadOnlyMemory<char> token, string fullName, CancellationToken cancellationToken)
    {
        var sent = await SendAsync(HttpMethod.Delete, Path(fullName), token, null, _ => true, cancellationToken).ConfigureAwait(false);
        return sent.IsSuccess ? Result.Success() : sent.IsCancelled ? Result<Unit>.Cancelled() : sent.Error!;
    }

    // Only "owner/name", each part escaped: nothing typed or received chooses another path of the API.
    private static string Path(string fullName)
    {
        var parts = fullName.Split('/');
        return parts.Length == 2 && parts.All(p => p.Length > 0 && p is not ("." or ".."))
            ? $"repos/{Uri.EscapeDataString(parts[0])}/{Uri.EscapeDataString(parts[1])}"
            : throw new ArgumentException("Not a repository name.", nameof(fullName));
    }

    private static HostedRepositoryDto Required(JsonElement element) => Parse(element) ?? throw new InvalidDataException();

    // An address that is not of github.com is never handed to Git.
    private static HostedRepositoryDto? Parse(JsonElement element)
    {
        var clone = Text(element, "clone_url");
        var fullName = Text(element, "full_name");
        if (!clone.StartsWith("https://github.com/", StringComparison.Ordinal) || fullName.Length == 0)
        {
            return null;
        }

        var admin = element.TryGetProperty("permissions", out var permissions) && permissions.ValueKind == JsonValueKind.Object
            && Flag(permissions, "admin");
        return new HostedRepositoryDto(
            fullName, Text(element, "name"), Text(element, "description"), Flag(element, "private"), Flag(element, "archived"),
            Text(element, "default_branch"), clone, admin);
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private async Task<Result<T>> SendAsync<T>(
        HttpMethod method, string path, ReadOnlyMemory<char> token, object? body, Func<JsonElement, T> read, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.ToString());
        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Result<T>.Cancelled();
        }

        // Once a change was sent, only an answer of the server says that it was not made.
        var isWrite = method != HttpMethod.Get;
        try
        {
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return isWrite && (int)response.StatusCode >= 500 ? ResultUnknown : FromStatus(response);
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(response.StatusCode == HttpStatusCode.NoContent || bytes.Length == 0 ? "{}"u8.ToArray() : bytes);
            return read(document.RootElement);
        }
        catch (Exception ex) when (isWrite && IsUnknown(ex))
        {
            return ResultUnknown;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Result<T>.Cancelled();
        }
        catch (OperationCanceledException)
        {
            return new Error("githost.timeout", "GitHub took too long to answer.", ErrorCategory.Timeout);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return new Error("githost.unreachable", "GitHub could not be reached.", ErrorCategory.Network);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException)
        {
            return new Error("githost.bad_response", "GitHub answered in an unexpected format.", ErrorCategory.Provider);
        }
    }

    private static Error ResultUnknown { get; } = new(
        "githost.result_unknown", "GitHub did not confirm the change; it may have been made. Check it on GitHub before trying again.",
        ErrorCategory.Network);

    // A connection that was never made carried nothing.
    private static bool IsUnknown(Exception ex) => ex switch
    {
        HttpRequestException http => http.HttpRequestError is not (HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
            or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError),
        OperationCanceledException or IOException or JsonException or InvalidDataException or InvalidOperationException => true,
        _ => false,
    };

    private static Error FromStatus(HttpResponseMessage response)
    {
        var status = (int)response.StatusCode;
        var limited = status == 429
            || (status == 403 && response.Headers.TryGetValues("x-ratelimit-remaining", out var left) && left.FirstOrDefault() == "0")
            || response.Headers.RetryAfter is not null;
        if (limited)
        {
            return new Error("githost.rate_limited", "GitHub limits requests; try again later.", ErrorCategory.Provider);
        }

        return status switch
        {
            401 => new Error("githost.authentication", "GitHub refused the token.", ErrorCategory.Authentication),
            403 => Error.Forbidden("githost.forbidden", "The token does not allow this."),
            404 => Error.NotFound("githost.not_found", "GitHub did not find it, or the token does not reach it."),
            422 => Error.Validation("githost.rejected", "GitHub refused the values, for example a name already in use."),
            _ => new Error("githost.server_error", $"GitHub answered with status {status}.", ErrorCategory.Provider),
        };
    }
}
