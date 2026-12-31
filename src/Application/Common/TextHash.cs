using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MyDataAdministrator.Application.Common;

/// <summary>The hash that ties a confirmation, the history and the audit trail to a text without keeping the text.</summary>
internal static class TextHash
{
    /// <summary>SHA-256 of the UTF-8 text, in uppercase hexadecimal.</summary>
    public static string Sha256(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>
    /// Adds one field of a canonical text to be hashed: its length comes first, so that two different lists of fields never give
    /// the same text, and a missing value is not an empty one.
    /// </summary>
    public static void AppendField(this StringBuilder text, string? value) =>
        text.Append(value is null ? "~" : value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value).Append('|');
}
