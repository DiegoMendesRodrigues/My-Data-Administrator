namespace MyDataAdministrator.Application.QueryExecution;

/// <summary>Limits applied to every query execution.</summary>
public sealed record QueryExecutionLimits
{
    /// <summary>Largest command text accepted, in characters.</summary>
    public int MaxSqlLength { get; init; } = 1_000_000;

    /// <summary>Largest command timeout a request may ask for, in seconds.</summary>
    public int MaxCommandTimeoutSeconds { get; init; } = 3600;

    /// <summary>Timeout applied when the request does not set one, in seconds.</summary>
    public int DefaultCommandTimeoutSeconds { get; init; } = 300;

    /// <summary>Rows read into the first page of each result set.</summary>
    public int MaxRowsPerPage { get; init; } = 500;

    /// <summary>Result sets materialized per execution; the rest are reported as truncated.</summary>
    public int MaxResultSets { get; init; } = 20;
}
