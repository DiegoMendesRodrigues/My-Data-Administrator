using System.Diagnostics.CodeAnalysis;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Engines.Connectivity;

/// <summary>
/// Static registry of the official connectors (DADS §10.1). Duplicate IDs fail at startup instead
/// of one connector silently winning.
/// </summary>
public sealed class ConnectorRegistry : IConnectorRegistry
{
    private readonly Dictionary<ConnectorId, IDatabaseConnector> _connectors;
    private readonly ConnectorDescriptor[] _descriptors;

    /// <summary>Creates the registry.</summary>
    /// <exception cref="InvalidOperationException">Two connectors share an ID, or an ID is blank.</exception>
    public ConnectorRegistry(IEnumerable<IDatabaseConnector> connectors)
    {
        ArgumentNullException.ThrowIfNull(connectors);

        _connectors = [];
        foreach (var connector in connectors)
        {
            var descriptor = connector.Descriptor;
            if (string.IsNullOrWhiteSpace(descriptor.Id))
            {
                throw new InvalidOperationException($"Connector {connector.GetType().FullName} has a blank ID.");
            }

            if (!_connectors.TryAdd(new ConnectorId(descriptor.Id), connector))
            {
                throw new InvalidOperationException($"Duplicate connector ID: '{descriptor.Id}'.");
            }
        }

        _descriptors = [.. _connectors.Values.Select(c => c.Descriptor).OrderBy(d => d.DisplayName, StringComparer.CurrentCulture)];
    }

    /// <inheritdoc />
    public IReadOnlyCollection<ConnectorDescriptor> GetAll() => _descriptors;

    /// <inheritdoc />
    public bool TryGet(ConnectorId id, [NotNullWhen(true)] out IDatabaseConnector? connector) =>
        _connectors.TryGetValue(id, out connector);

    /// <inheritdoc />
    public IDatabaseConnector GetRequired(ConnectorId id) =>
        _connectors.TryGetValue(id, out var connector)
            ? connector
            : throw new KeyNotFoundException($"Connector '{id}' is not registered.");
}
