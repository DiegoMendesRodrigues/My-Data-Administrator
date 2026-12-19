using System.Diagnostics.CodeAnalysis;

namespace MyDataAdministrator.Security;

/// <summary>
/// Keys of stored secrets: a new random GUID per secret, so a key never carries a connection
/// name, host or user name (ADR-MDA-003).
/// </summary>
public static class SecretKeys
{
    /// <summary>Creates a new key.</summary>
    public static string New() => Guid.NewGuid().ToString("N");

    /// <summary>Whether <paramref name="key"/> has the format produced by <see cref="New"/>.</summary>
    public static bool IsValid([NotNullWhen(true)] string? key) =>
        key is { Length: 32 } && Guid.TryParseExact(key, "N", out _) && key.ToLowerInvariant() == key;
}
