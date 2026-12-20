namespace MyDataAdministrator.Domain.Capabilities;

/// <summary>Well-known capability keys. Connectors may declare more.</summary>
public static class CapabilityKeys
{
    /// <summary>Execute queries and commands.</summary>
    public const string QueryExecute = "query.execute";

    /// <summary>Cancel a running query.</summary>
    public const string QueryCancel = "query.cancel";

    /// <summary>Explicit transactions.</summary>
    public const string Transactions = "transactions";

    /// <summary>Browse metadata (catalogs, schemas, tables...).</summary>
    public const string MetadataBrowse = "metadata.browse";

    /// <summary>Generate the create script of an object.</summary>
    public const string MetadataCreateScript = "metadata.create_script";

    /// <summary>Edit rows of a table (update, insert, delete) with an explicit save.</summary>
    public const string DataEdit = "data.edit";

    /// <summary>Export a table or a result to a file.</summary>
    public const string DataExport = "data.export";

    /// <summary>Import a file into a table.</summary>
    public const string DataImport = "data.import";

    /// <summary>Open a table or view as a paged, sorted and filtered grid.</summary>
    public const string DataBrowse = "data.browse";
}
