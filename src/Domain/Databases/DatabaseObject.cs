namespace MyDataAdministrator.Domain.Databases;

/// <summary>Kind of database object shown in the object explorer.</summary>
public enum DatabaseObjectKind
{
    /// <summary>Server.</summary>
    Server,

    /// <summary>Database or catalog.</summary>
    Catalog,

    /// <summary>Schema.</summary>
    Schema,

    /// <summary>Table.</summary>
    Table,

    /// <summary>View.</summary>
    View,

    /// <summary>Materialized view.</summary>
    MaterializedView,

    /// <summary>Column.</summary>
    Column,

    /// <summary>Index.</summary>
    Index,

    /// <summary>Constraint.</summary>
    Constraint,

    /// <summary>Stored procedure.</summary>
    Procedure,

    /// <summary>Function.</summary>
    Function,

    /// <summary>Trigger.</summary>
    Trigger,

    /// <summary>Sequence.</summary>
    Sequence,

    /// <summary>Document collection.</summary>
    Collection,

    /// <summary>User-defined data type or domain.</summary>
    DataType,

    /// <summary>Aggregate function.</summary>
    Aggregate,

    /// <summary>Package of procedures and functions (Oracle, Firebird).</summary>
    Package,

    /// <summary>Synonym of another object (Oracle, SQL Server).</summary>
    Synonym,

    /// <summary>Object the connector could not classify.</summary>
    Unknown,
}

/// <summary>A database object as reported by a connector.</summary>
/// <param name="Id">Connector-defined identifier, stable within a session.</param>
/// <param name="Name">Object name.</param>
/// <param name="Kind">Object kind.</param>
/// <param name="ParentId">Identifier of the parent object, if any.</param>
/// <param name="Schema">Schema name, if applicable.</param>
/// <param name="DataType">Display data type (columns).</param>
/// <param name="IsNullable">Whether the column accepts nulls.</param>
/// <param name="IsPrimaryKey">Whether the column belongs to the primary key.</param>
/// <param name="NativeType">Type name as the server reports it.</param>
/// <param name="Properties">Extra connector-specific properties.</param>
public sealed record DatabaseObject(
    string Id,
    string Name,
    DatabaseObjectKind Kind,
    string? ParentId,
    string? Schema,
    string? DataType,
    bool? IsNullable,
    bool? IsPrimaryKey,
    string? NativeType,
    IReadOnlyDictionary<string, string?> Properties)
{
    /// <summary>Property of a constraint that says what it is: <c>PK</c>, <c>UK</c>, <c>FK</c> or <c>CK</c>.</summary>
    public const string ConstraintTypeProperty = "constraint_type";

    /// <summary>Property that marks a column of the unique, non-null index that identifies the rows of a table without primary key.</summary>
    public const string RowKeyProperty = "row_key";

    /// <summary>On an index, the name of its table, so a list of indexes can say which one each belongs to.</summary>
    public const string TableProperty = "table";

    /// <summary>On a table, <c>true</c> when its data lives outside the database: foreign, external or nickname (ADR-MDA-070).</summary>
    public const string ForeignProperty = "foreign";

    /// <summary>Whether it is a foreign table.</summary>
    public bool IsForeign => Properties.TryGetValue(ForeignProperty, out var foreign) && foreign == "true";

    /// <summary>Whether the column identifies the rows: part of the primary key or of the row-key index.</summary>
    public bool IsRowKey => IsPrimaryKey == true || (Properties.TryGetValue(RowKeyProperty, out var value) && value == "true");
}
