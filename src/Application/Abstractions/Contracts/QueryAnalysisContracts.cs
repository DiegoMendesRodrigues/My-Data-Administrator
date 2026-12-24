namespace MyDataAdministrator.Application.Contracts.Monitoring;

/// <summary>One statement of the server's statistics.</summary>
/// <param name="QueryText">The statement as the server normalizes it (cut to 1000 characters); never logged or audited.</param>
/// <param name="Calls">How many times it ran.</param>
/// <param name="TotalMilliseconds">Total time.</param>
/// <param name="MeanMilliseconds">Mean time per call.</param>
/// <param name="Rows">Rows returned or processed.</param>
public sealed record TopQueryDto(string QueryText, long? Calls, double? TotalMilliseconds, double? MeanMilliseconds, long? Rows);

/// <summary>The costliest statements.</summary>
/// <param name="Items">Most expensive first.</param>
/// <param name="Origin">Where the numbers come from.</param>
/// <param name="Granularity">Always <c>cumulative</c>: since the statistics were created or reset.</param>
/// <param name="CollectedAtUtc">When it was read.</param>
public sealed record TopQueriesDto(IReadOnlyList<TopQueryDto> Items, string Origin, string Granularity, DateTimeOffset CollectedAtUtc);

/// <summary>Asks for the plan of a statement; it is never run.</summary>
/// <param name="SessionId">The application session.</param>
/// <param name="Statement">One statement.</param>
public sealed record ExplainRequest(Guid SessionId, string Statement);

/// <summary>The plan as the server prints it, one line per row; indentation shows the tree.</summary>
/// <param name="Lines">The lines (a header line comes first when the server answers in columns).</param>
/// <param name="Origin">Where the plan comes from.</param>
/// <param name="Truncated">The plan was longer than what is shown.</param>
public sealed record PlanDto(IReadOnlyList<string> Lines, string Origin, bool Truncated = false);

/// <summary>The plan as a tree.</summary>
/// <param name="Root">The first step, or <c>null</c> when the answer could not be read as a tree.</param>
/// <param name="Raw">The answer of the server as it came, to read or copy.</param>
/// <param name="Origin">Where the plan comes from.</param>
public sealed record PlanTreeDto(MyDataAdministrator.Application.Abstractions.Connectors.PlanNode? Root, string Raw, string Origin);

/// <summary>An index the server's own statistics point at.</summary>
/// <param name="Kind"><c>unused</c> or <c>missing</c>.</param>
/// <param name="ObjectName">The index or the table.</param>
/// <param name="Detail">What the server says (columns, table).</param>
/// <param name="Evidence">The number that backs it (scans, impact).</param>
public sealed record IndexFindingDto(string Kind, string ObjectName, string? Detail, double? Evidence);

/// <summary>The index findings.</summary>
/// <param name="Items">The findings.</param>
/// <param name="Origin">Where they come from.</param>
/// <param name="CollectedAtUtc">When they were read.</param>
public sealed record IndexFindingsDto(IReadOnlyList<IndexFindingDto> Items, string Origin, DateTimeOffset CollectedAtUtc);
