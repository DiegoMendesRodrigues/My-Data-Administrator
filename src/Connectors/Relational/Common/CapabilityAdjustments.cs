using MyDataAdministrator.Domain.Capabilities;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>Helper for managed services that reuse a connector and differ in a few capabilities (ADR-MDA-030).</summary>
public static class CapabilityAdjustments
{
    /// <summary>Returns the list with each capability of <paramref name="replacements"/> in place of the one with the same key.</summary>
    /// <param name="capabilities">Capabilities declared by the base connector.</param>
    /// <param name="replacements">Capabilities that differ in the managed service; each key must exist in the list.</param>
    public static CapabilityDescriptor[] Replace(CapabilityDescriptor[] capabilities, params CapabilityDescriptor[] replacements)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        ArgumentNullException.ThrowIfNull(replacements);
        var result = (CapabilityDescriptor[])capabilities.Clone();
        foreach (var replacement in replacements)
        {
            var index = Array.FindIndex(result, c => c.Key == replacement.Key);
            if (index < 0)
            {
                throw new InvalidOperationException($"The capability '{replacement.Key}' is not declared by the base connector.");
            }

            result[index] = replacement;
        }

        return result;
    }
}
