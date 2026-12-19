namespace MyDataAdministrator.Domain.Connections;

/// <summary>
/// Opaque pointer to a secret kept in the operating-system secret store. It never holds the
/// secret itself.
/// </summary>
/// <param name="Provider">Secret store that owns the secret.</param>
/// <param name="Key">Key of the secret inside that store.</param>
public sealed record SecretReference(string Provider, string Key)
{
    /// <inheritdoc />
    public override string ToString() => $"{Provider}:{Key}";
}
