using System.Diagnostics.CodeAnalysis;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// The fixed list of official connectors. Duplicate identifiers fail at startup; there is no
/// plugin discovery (DADS §10.1).
/// </summary>
public interface IConnectorRegistry
{
    /// <summary>Descriptors of every registered connector.</summary>
    IReadOnlyCollection<ConnectorDescriptor> GetAll();

    /// <summary>Finds a connector.</summary>
    bool TryGet(ConnectorId id, [NotNullWhen(true)] out IDatabaseConnector? connector);

    /// <summary>Gets a connector that must exist.</summary>
    /// <exception cref="KeyNotFoundException">The connector is not registered.</exception>
    IDatabaseConnector GetRequired(ConnectorId id);
}
