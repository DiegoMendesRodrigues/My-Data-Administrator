namespace MyDataAdministrator.Domain.Capabilities;

/// <summary>Helpers for <see cref="CapabilityState"/>.</summary>
public static class CapabilityStateExtensions
{
    /// <summary>Whether a capability in this state can be used, at least partially.</summary>
    public static bool IsUsable(this CapabilityState state) =>
        state is CapabilityState.Complete or CapabilityState.Partial or CapabilityState.ReadOnly;
}
