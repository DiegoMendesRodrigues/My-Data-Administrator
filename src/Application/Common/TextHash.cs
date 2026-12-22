using System.Security.Cryptography;
using System.Text;

namespace MyDataAdministrator.Application.Common;

/// <summary>The hash that ties a confirmation, the history and the audit trail to a text without keeping the text.</summary>
internal static class TextHash
{
    /// <summary>SHA-256 of the UTF-8 text, in uppercase hexadecimal.</summary>
    public static string Sha256(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
