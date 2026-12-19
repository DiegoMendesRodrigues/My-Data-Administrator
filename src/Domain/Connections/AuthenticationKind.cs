namespace MyDataAdministrator.Domain.Connections;

/// <summary>How a connection authenticates to the server.</summary>
public enum AuthenticationKind
{
    /// <summary>No authentication (e.g. local file databases).</summary>
    None,

    /// <summary>User name and password.</summary>
    UsernamePassword,

    /// <summary>Operating-system integrated authentication.</summary>
    Integrated,

    /// <summary>Client certificate.</summary>
    Certificate,

    /// <summary>Access token.</summary>
    Token,

    /// <summary>External identity provider.</summary>
    ExternalIdentity,
}
