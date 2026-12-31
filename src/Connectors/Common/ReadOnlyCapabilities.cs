using MyDataAdministrator.Domain.Capabilities;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>Capabilities that every read-only connector declares the same way.</summary>
public static class ReadOnlyCapabilities
{
    /// <summary>What a connector that only reads does not support: transactions, schema work, edits, export, import and administration.</summary>
    /// <param name="note">Why the connector does not write, with the ADR that decided it.</param>
    /// <param name="declared">Keys the connector supports and declares by itself, left out here.</param>
    public static IEnumerable<CapabilityDescriptor> Unsupported(string note, params string[] declared) =>
        All(note).Where(c => !declared.Contains(c.Key));

    private static CapabilityDescriptor[] All(string note) =>
    [
        new(CapabilityKeys.Transactions, CapabilityState.Unsupported, note),
        new(CapabilityKeys.SchemaRead, CapabilityState.Unsupported, "The connector has no relational structure to read."),
        new(CapabilityKeys.DataTransfer, CapabilityState.Unsupported, "The connector is read-only and has no tables to write."),
        new(CapabilityKeys.SchemaSync, CapabilityState.Unsupported, "The connector has no relational structure to change."),
        new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Unsupported, "The connector has no DDL."),
        new(CapabilityKeys.DataEdit, CapabilityState.Unsupported, note),
        new(CapabilityKeys.DocumentEdit, CapabilityState.Unsupported, "The connector does not edit documents."),
        new(CapabilityKeys.KeyEdit, CapabilityState.Unsupported, "The connector does not edit keys."),
        new(CapabilityKeys.ContainerAdmin, CapabilityState.Unsupported, note),
        new(CapabilityKeys.IndexAdmin, CapabilityState.Unsupported, note),
        new(CapabilityKeys.DataExport, CapabilityState.Unsupported, note),
        new(CapabilityKeys.DataImport, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AdminTableCreate, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AdminTableRename, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AdminTableTruncate, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AdminTableDrop, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AdminSchemaCreate, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AdminSchemaDrop, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AdminObjectDrop, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AdminSequenceWrite, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AdminIndexCreate, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AdminIndexDrop, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AccessRead, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Unsupported, note),
        new(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Unsupported, note),
    ];
}
