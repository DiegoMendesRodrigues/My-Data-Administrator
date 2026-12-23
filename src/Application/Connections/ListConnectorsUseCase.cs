using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;

namespace MyDataAdministrator.Application.Connections;

internal sealed class ListConnectorsUseCase(IConnectorRegistry connectors) : IListConnectorsUseCase
{
    public IReadOnlyList<ConnectorDto> Execute() =>
        [.. connectors.GetAll()
            .OrderBy(d => d.DisplayName, StringComparer.CurrentCulture)
            .Select(d => new ConnectorDto(d.Id, d.DisplayName, d.Family, d.SupportedAuthenticationKinds, d.ProviderOptionKeys, d.Tls))];
}
