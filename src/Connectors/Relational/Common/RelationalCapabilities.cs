using MyDataAdministrator.Domain.Capabilities;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>Capabilities that relational connectors declare the same way.</summary>
public static class RelationalCapabilities
{
    /// <summary>What only document and key-value databases have.</summary>
    public static IReadOnlyList<CapabilityDescriptor> NoDocumentsOrKeys { get; } =
    [
        new(CapabilityKeys.DocumentEdit, CapabilityState.Unsupported, "A relational database has no documents to edit."),
        new(CapabilityKeys.ContainerAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
        new(CapabilityKeys.IndexAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
        new(CapabilityKeys.KeyEdit, CapabilityState.Unsupported, "A relational database has no keys to edit."),
    ];

    /// <summary>For a database whose users and roles the application does not manage.</summary>
    public static IReadOnlyList<CapabilityDescriptor> NoAccessControl { get; } =
    [
        new(CapabilityKeys.AccessRead, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
        new(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
        new(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
    ];
}
