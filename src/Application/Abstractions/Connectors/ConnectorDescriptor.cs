namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Static description of an official connector.</summary>
/// <param name="Id">Unique connector identifier, e.g. <c>sqlite</c>.</param>
/// <param name="DisplayName">Name shown to the user.</param>
/// <param name="Family">Family, e.g. <c>Relational</c>.</param>
/// <param name="Version">Connector version.</param>
/// <param name="SupportedPlatforms">Platforms the connector runs on.</param>
/// <param name="SupportedAuthenticationKinds">Authentication methods the connector accepts.</param>
/// <param name="Tls">TLS settings the connector accepts (ADR-MDA-063); none when it has no such settings.</param>
/// <param name="HasSchemas">Whether objects are organized in schemas inside a database, shown in an "Esquemas" folder (ADR-MDA-070).</param>
/// <param name="ProviderOptionKeys">Keys of the connector-specific options a profile may carry (ADR-MDA-028); none when the connector has no options.</param>
public sealed record ConnectorDescriptor(
    string Id,
    string DisplayName,
    string Family,
    string Version,
    IReadOnlyList<string> SupportedPlatforms,
    IReadOnlyList<string> SupportedAuthenticationKinds,
    IReadOnlyList<string>? ProviderOptionKeys = null,
    TlsSupport? Tls = null,
    bool HasSchemas = false)
{
    /// <summary>
    /// For connectors that reach one database per session and can open others of the same server (ADR-MDA-072): the
    /// database used when the connection names none. Null when there is nothing else to open.
    /// </summary>
    public string? DefaultDatabase { get; init; }

    /// <summary>What the connector can do with a connection route (ADR-MDA-088).</summary>
    public NetworkSupport Network { get; init; } = NetworkSupport.None;

    /// <summary>Whether statements may carry named parameters (<c>:name</c>); false where the driver binds only by position.</summary>
    public bool NamedParameters { get; init; } = true;
}
