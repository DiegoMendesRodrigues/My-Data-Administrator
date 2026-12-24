using System.Security.Cryptography;
using System.Text;

namespace MyDataAdministrator.Connectors.Relational.Access;

/// <summary>
/// The SCRAM-SHA-256 verifier PostgreSQL stores (RFC 5802 and 7677). Sending it instead of the password keeps the password out of
/// the server's statement log and catalog.
/// </summary>
public static class ScramSha256
{
    private const int Iterations = 4096;

    /// <summary>The verifier with a new random salt.</summary>
    public static string Verifier(string password) => Verifier(password, RandomNumberGenerator.GetBytes(16), Iterations);

    /// <summary>The verifier for a known salt, as <c>SCRAM-SHA-256$iterations:salt$storedKey:serverKey</c>.</summary>
    public static string Verifier(string password, byte[] salt, int iterations)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(salt);

        // NFKC as the clients do (Npgsql), so the password typed there derives the same keys.
        var bytes = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormKC));
        var salted = Rfc2898DeriveBytes.Pbkdf2(bytes, salt, iterations, HashAlgorithmName.SHA256, 32);
        var stored = SHA256.HashData(HMACSHA256.HashData(salted, "Client Key"u8));
        var server = HMACSHA256.HashData(salted, "Server Key"u8);
        CryptographicOperations.ZeroMemory(bytes);
        CryptographicOperations.ZeroMemory(salted);
        return $"SCRAM-SHA-256${iterations}:{Convert.ToBase64String(salt)}${Convert.ToBase64String(stored)}:{Convert.ToBase64String(server)}";
    }
}
