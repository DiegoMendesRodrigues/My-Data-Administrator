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

    /// <summary>Edit one document at a time of a document database (ADR-MDA-080).</summary>
    public const string DocumentEdit = "data.document_edit";

    /// <summary>Change one key at a time of a key-value database (ADR-MDA-081).</summary>
    public const string KeyEdit = "data.key_edit";

    /// <summary>Administering databases, collections, views and validators of a non-relational database (ADR-MDA-096).</summary>
    public const string ContainerAdmin = "data.container_admin";

    /// <summary>Creating and removing indexes of a non-relational database (ADR-MDA-096).</summary>
    public const string IndexAdmin = "data.index_admin";

    /// <summary>Export a table or a result to a file.</summary>
    public const string DataExport = "data.export";

    /// <summary>Import a file into a table.</summary>
    public const string DataImport = "data.import";

    /// <summary>Create a table.</summary>
    public const string AdminTableCreate = "admin.table.create";

    /// <summary>Rename a table.</summary>
    public const string AdminTableRename = "admin.table.rename";

    /// <summary>Remove every row of a table.</summary>
    public const string AdminTableTruncate = "admin.table.truncate";

    /// <summary>Drop a table.</summary>
    public const string AdminTableDrop = "admin.table.drop";

    /// <summary>Create a schema.</summary>
    public const string AdminSchemaCreate = "admin.schema.create";

    /// <summary>Drop a schema.</summary>
    public const string AdminSchemaDrop = "admin.schema.drop";

    /// <summary>Drop a view (and other objects of the schema).</summary>
    public const string AdminObjectDrop = "admin.object.drop";

    /// <summary>Creating and altering sequences (ADR-MDA-093); dropping one is <see cref="AdminObjectDrop"/>.</summary>
    public const string AdminSequenceWrite = "admin.sequence.write";

    /// <summary>Create an index.</summary>
    public const string AdminIndexCreate = "admin.index.create";

    /// <summary>Drop an index.</summary>
    public const string AdminIndexDrop = "admin.index.drop";

    /// <summary>Read the structure of the database (tables, columns, keys, indexes) as a neutral snapshot.</summary>
    public const string SchemaRead = "schema.read";

    /// <summary>Apply the differences between two structures to a database (RF-MDA-043).</summary>
    public const string SchemaSync = "schema.sync";

    /// <summary>The database undoes a failed DDL script as a whole (transactional DDL).</summary>
    public const string SchemaTransactionalDdl = "schema.transactional_ddl";

    /// <summary>Copy the rows of a table into a table of another open connection (RF-MDA-044).</summary>
    public const string DataTransfer = "data.transfer";

    /// <summary>Open a table or view as a paged, sorted and filtered grid.</summary>
    public const string DataBrowse = "data.browse";

    /// <summary>See users, roles and their privileges (ADR-MDA-069).</summary>
    public const string AccessRead = "access.read";

    /// <summary>Create, change and drop users and roles.</summary>
    public const string AccessPrincipalsWrite = "access.principals.write";

    /// <summary>Grant and revoke roles and privileges.</summary>
    public const string AccessPrivilegesWrite = "access.privileges.write";
}
