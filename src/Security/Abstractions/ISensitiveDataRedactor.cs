namespace MyDataAdministrator.Security;

/// <summary>
/// Masks secrets in free text before it reaches logs or diagnostics (DADS §16.2): connection
/// string passwords and tokens, Authorization headers and credentials embedded in URIs.
/// </summary>
public interface ISensitiveDataRedactor
{
    /// <summary>Returns <paramref name="value"/> with every recognized secret replaced.</summary>
    string Redact(string value);
}
