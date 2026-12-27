using System.Text.RegularExpressions;

namespace MyDataAdministrator.Infrastructure.Git;

/// <summary>Addresses a repository may come from or go to: https and SSH, never with a password.</summary>
internal static partial class GitUrls
{
    [GeneratedRegex(@"^(https://[A-Za-z0-9\[][^/@\s]*(/\S*)?|ssh://([A-Za-z0-9_][^:/@\s]*@)?[A-Za-z0-9\[][^/@\s]*/\S+|[A-Za-z0-9_][^:/@\s]*@[A-Za-z0-9\[][^:/@\s]*:[^\s:][^\s]*)$")]
    private static partial Regex Address();

    [GeneratedRegex(@"(?<=://)[^/@\s]+@")]
    private static partial Regex UserInfo();

    /// <summary>Whether an address is accepted.</summary>
    public static bool IsAccepted(string url) => url.Length <= 2_000 && !url.Any(char.IsControl) && Address().IsMatch(url);

    /// <summary>A text without the user and password of any address in it.</summary>
    public static string Mask(string text) => UserInfo().Replace(text, "***@");
}
