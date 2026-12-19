namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Static description of an official connector.</summary>
/// <param name="Id">Unique connector identifier, e.g. <c>sqlite</c>.</param>
/// <param name="DisplayName">Name shown to the user.</param>
/// <param name="Family">Family, e.g. <c>Relational</c>.</param>
/// <param name="Version">Connector version.</param>
/// <param name="SupportedPlatforms">Platforms the connector runs on.</param>
/// <param name="SupportedAuthenticationKinds">Authentication methods the connector accepts.</param>
public sealed record ConnectorDescriptor(
    string Id,
    string DisplayName,
    string Family,
    string Version,
    IReadOnlyList<string> SupportedPlatforms,
    IReadOnlyList<string> SupportedAuthenticationKinds);
