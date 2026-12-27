namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>What a typed statement does to the transaction of its session (ADR-MDA-056 item 4, ADR-MDA-089).</summary>
public enum TransactionEffect
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>A transaction may be open from here on.</summary>
    Begins,

    /// <summary>The open transaction ends.</summary>
    Ends,

    /// <summary>The session stops committing on its own.</summary>
    ManualCommitOn,

    /// <summary>The session commits on its own again.</summary>
    ManualCommitOff,
}

/// <summary>Reads the transaction control of one statement per dialect.</summary>
public interface ITransactionControlDetector
{
    /// <summary>The effect of <paramref name="statementText"/> for the given connector.</summary>
    TransactionEffect Detect(string connectorId, string statementText);
}
