namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>A folder of objects the explorer shows even when empty, because the connector reads that kind (ADR-MDA-070).</summary>
public enum SchemaFolder
{
    /// <summary>Tables.</summary>
    Tables,

    /// <summary>Views.</summary>
    Views,

    /// <summary>Materialized views.</summary>
    MaterializedViews,

    /// <summary>Indexes of every table of the schema or database.</summary>
    Indexes,

    /// <summary>Functions.</summary>
    Functions,

    /// <summary>Stored procedures.</summary>
    Procedures,

    /// <summary>Sequences.</summary>
    Sequences,

    /// <summary>Foreign (external) tables: tables with <c>DatabaseObject.ForeignProperty</c>.</summary>
    ForeignTables,

    /// <summary>User-defined data types and domains, read only when the folder is opened.</summary>
    DataTypes,

    /// <summary>Aggregate functions, read only when the folder is opened.</summary>
    Aggregates,

    /// <summary>Packages of procedures and functions, read only when the folder is opened.</summary>
    Packages,

    /// <summary>Synonyms, read only when the folder is opened.</summary>
    Synonyms,

    /// <summary>Triggers of every table of the schema or database, read only when the folder is opened.</summary>
    Triggers,
}
