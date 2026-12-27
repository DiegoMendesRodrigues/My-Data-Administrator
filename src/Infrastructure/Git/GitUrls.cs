using System.Text.RegularExpressions;

namespace MyDataAdministrator.Infrastructure.Git;

/// <summary>Addresses a repository may come from or go to: https and SSH, never with a password.</summary>
internal static partial class GitUrls
{
    [GeneratedRegex(@"^(https://[A-Za-z0-9\[][^/@\s]*(/\S*)?|ssh://([A-Za-z0-9_][^:/@\s]*@)?[A-Za-z0-9\[][^/@\s]*/\S+|[A-Za-z0-9_][^:/@\s]*@[A-Za-z0-9\[][^:/@\s]*:[^\s:][^\s]*)$")]
    private static partial Regex Address();

    // A "?", "#" or "\" ends the host: what comes before it is not a user name and must stay in sight.
    [GeneratedRegex(@"(?<=://)[^/?#\\@\s]+@")]
    private static partial Regex UserInfo();

    /// <summary>Whether an address is accepted.</summary>
    public static bool IsAccepted(string url) => url.Length <= 2_000 && !url.Any(char.IsControl) && Address().IsMatch(url);

    /// <summary>
    /// Whether a push may go to an address: accepted, or https with a user name and no password, and with nothing in the host
    /// part that could make it read as another host.
    /// </summary>
    public static bool IsAcceptedDestination(string url)
    {
        if (url.StartsWith("https://", StringComparison.Ordinal))
        {
            var authority = url["https://".Length..].Split('/')[0];
            var at = authority.IndexOf('@', StringComparison.Ordinal);
            if (authority.AsSpan().IndexOfAny('?', '#', '\\') >= 0 || (at >= 0 && authority.AsSpan(0, at).Contains(':')))
            {
                return false;
            }

            return IsAccepted("https://" + url["https://".Length..][(at + 1)..]);
        }

        return IsAccepted(url);
    }

    /// <summary>A text without the user and password of any address in it.</summary>
    public static string Mask(string text) => UserInfo().Replace(text, "***@");
}
