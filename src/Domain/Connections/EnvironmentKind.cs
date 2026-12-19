namespace MyDataAdministrator.Domain.Connections;

/// <summary>Environment a connection points to; drives safety prompts and visual cues.</summary>
public enum EnvironmentKind
{
    /// <summary>Local database on the user's computer.</summary>
    Local,

    /// <summary>Development environment.</summary>
    Development,

    /// <summary>Test environment.</summary>
    Test,

    /// <summary>Staging or homologation environment.</summary>
    Staging,

    /// <summary>Production environment.</summary>
    Production,

    /// <summary>Managed cloud service.</summary>
    Cloud,

    /// <summary>Any other environment.</summary>
    Other,
}
