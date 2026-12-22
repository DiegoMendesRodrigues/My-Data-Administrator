using System.Net;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Ai;

/// <summary>Which addresses a provider may use (ADR-MDA-048): a local kind only reaches this computer.</summary>
internal static class AiEndpointRules
{
    /// <summary>Default address of a kind, shown when the field is empty.</summary>
    public static string DefaultFor(string kind) => kind switch
    {
        AiProviderKinds.Anthropic => "https://api.anthropic.com/",
        AiProviderKinds.OpenAi => "https://api.openai.com/",
        AiProviderKinds.Ollama => "http://localhost:11434",
        _ => "http://localhost:1234",
    };

    /// <summary>The address to use: fixed for remote kinds, checked for local ones.</summary>
    public static Result<Uri> Resolve(string kind, string? typed) => AiProviderKinds.IsRemote(kind)
        ? new Uri(DefaultFor(kind))
        : CheckLocal(string.IsNullOrWhiteSpace(typed) ? DefaultFor(kind) : typed);

    public static bool IsLoopback(Uri uri) =>
        string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address));

    public static Result<Uri> CheckLocal(string? endpoint)
    {
        if (!Uri.TryCreate(endpoint?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return Error.Validation("ai.endpoint_invalid", "The address must be an http or https address.");
        }

        if (uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
        {
            return Error.Validation("ai.endpoint_invalid", "The address cannot carry credentials, a query or a fragment.");
        }

        return IsLoopback(uri) ? uri : Error.Validation("ai.endpoint_not_local", "A local provider only accepts an address of this computer (localhost, 127.0.0.1 or ::1).");
    }
}
