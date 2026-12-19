namespace MyDataAdministrator.Domain.Capabilities;

/// <summary>How far a connector supports a capability.</summary>
public enum CapabilityState
{
    /// <summary>Fully supported.</summary>
    Complete,

    /// <summary>Supported with limitations, described in the explanation.</summary>
    Partial,

    /// <summary>Only reading is supported.</summary>
    ReadOnly,

    /// <summary>Not supported by the connector or server.</summary>
    Unsupported,

    /// <summary>Supported in principle but unavailable now (version, permission, edition).</summary>
    Unavailable,
}

/// <summary>Support level of one capability.</summary>
/// <param name="Key">Capability key, e.g. <c>query.execute</c>.</param>
/// <param name="State">Support level.</param>
/// <param name="Explanation">Why the capability is limited, if it is.</param>
/// <param name="Conditions">Conditions for the capability to apply (version, edition...).</param>
public sealed record CapabilityDescriptor(
    string Key,
    CapabilityState State,
    string? Explanation = null,
    IReadOnlyList<string>? Conditions = null)
{
    /// <summary>Whether the capability can be used, at least partially.</summary>
    public bool IsUsable => State.IsUsable();
}

/// <summary>Capabilities a connector declares for a given server and context.</summary>
/// <param name="ConnectorId">Connector identifier.</param>
/// <param name="ConnectorVersion">Connector version.</param>
/// <param name="ServerVersion">Server version the manifest applies to, if known.</param>
/// <param name="Capabilities">Declared capabilities.</param>
public sealed record CapabilityManifest(
    string ConnectorId,
    string ConnectorVersion,
    string? ServerVersion,
    IReadOnlyList<CapabilityDescriptor> Capabilities)
{
    /// <summary>Finds a capability by key, ignoring case.</summary>
    public CapabilityDescriptor? Find(string key) =>
        Capabilities.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>The state of a capability; <see cref="CapabilityState.Unsupported"/> when undeclared.</summary>
    public CapabilityState GetState(string key) => Find(key)?.State ?? CapabilityState.Unsupported;
}
