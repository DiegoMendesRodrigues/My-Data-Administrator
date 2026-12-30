using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Application.Connections;

internal sealed class ListConnectorsUseCase(IConnectorRegistry connectors) : IListConnectorsUseCase
{
    public IReadOnlyList<ConnectorDto> Execute() =>
        [.. connectors.GetAll()
            .OrderBy(d => d.DisplayName, StringComparer.CurrentCulture)
            .Select(ToDto)];

    private ConnectorDto ToDto(ConnectorDescriptor descriptor)
    {
        var found = connectors.TryGet(new ConnectorId(descriptor.Id), out var connector);
        var actions = found ? connector!.AdminActions : null;
        return new ConnectorDto(descriptor.Id, descriptor.DisplayName, descriptor.Family, descriptor.SupportedAuthenticationKinds,
            descriptor.ProviderOptionKeys, descriptor.Tls, actions?.SupportsVacuumTable == true, actions?.SupportsVacuumDatabase == true,
            found && connector!.AccessControl is not null, descriptor.HasSchemas, found ? connector!.SchemaFolders : null, found ? connector!.Catalog?.Folders : null, found && connector!.Monitoring is not null, found && connector!.Debugger is not null)
        {
            DroppableKinds = actions is null ? [] : [.. Enum.GetValues<DatabaseObjectKind>().Where(actions.CanDropObject)],
            EditableKinds = actions is null ? [] : [.. Enum.GetValues<DatabaseObjectKind>().Where(actions.CanEditDefinition)],
            Sequences = actions?.SequenceOptions ?? default,
            RoutineTemplates = actions is null ? new Dictionary<DatabaseObjectKind, string>() : new[] { DatabaseObjectKind.Function, DatabaseObjectKind.Procedure }
                .Select(k => (Kind: k, Text: actions.BuildRoutineTemplate(k)))
                .Where(t => t.Text is not null)
                .ToDictionary(t => t.Kind, t => t.Text!),
            RefreshesViews = actions?.SupportsMaterializedViewRefresh == true,
            DefaultDatabase = descriptor.DefaultDatabase,
            Network = descriptor.Network.Modes,
            Sources = found ? connector!.ListSources() : null,
        };
    }
}
