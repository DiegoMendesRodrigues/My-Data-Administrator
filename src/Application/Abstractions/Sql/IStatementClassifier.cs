namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>What a command intends to do, as far as the classifier can tell.</summary>
public enum StatementIntent
{
    /// <summary>Only reads data or metadata.</summary>
    Read,

    /// <summary>Changes data (insert, update, delete, merge...).</summary>
    Write,

    /// <summary>Changes the schema (create, alter, drop...).</summary>
    SchemaChange,

    /// <summary>Administrative command (grants, configuration, backup...).</summary>
    Administrative,

    /// <summary>Could not be classified; treated as not read-only.</summary>
    Unknown,
}

/// <summary>
/// Classifies command text per dialect. Used for read-only enforcement and risk prompts, which
/// prevent accidents; authorization itself remains with the database server.
/// </summary>
public interface IStatementClassifier
{
    /// <summary>Classifies <paramref name="commandText"/> for the given connector.</summary>
    StatementIntent Classify(string connectorId, string commandText);
}
