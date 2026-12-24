using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational.Plans;

/// <summary>Which database's plan.</summary>
public enum PlanFlavor
{
    /// <summary>PostgreSQL and the services compatible with it.</summary>
    PostgreSql,

    /// <summary>SQL Server and Azure SQL.</summary>
    SqlServer,

    /// <summary>MySQL.</summary>
    MySql,

    /// <summary>MariaDB.</summary>
    MariaDb,

    /// <summary>SQLite.</summary>
    Sqlite,

    /// <summary>DuckDB.</summary>
    DuckDb,
}

/// <summary>Estimated plans of the relational connectors (ADR-MDA-066); no <c>ANALYZE</c>, so nothing is run.</summary>
public sealed class RelationalPlanProvider(PlanFlavor flavor) : IPlanProvider
{
    /// <inheritdoc />
    public string Origin => flavor switch
    {
        PlanFlavor.PostgreSql => "EXPLAIN (FORMAT JSON)",
        PlanFlavor.SqlServer => "SET SHOWPLAN_XML",
        PlanFlavor.MySql or PlanFlavor.MariaDb => "EXPLAIN FORMAT=JSON",
        PlanFlavor.Sqlite => "EXPLAIN QUERY PLAN",
        _ => "EXPLAIN (FORMAT JSON)",
    };

    /// <inheritdoc />
    public Result<PlanScript> BuildEstimatedPlan(string statement)
    {
        var text = (statement ?? string.Empty).Trim().TrimEnd(';').Trim();
        if (text.Length == 0)
        {
            return Error.Validation("monitor.plan_empty", "There is no statement to explain.");
        }

        if (flavor == PlanFlavor.SqlServer)
        {
            return new PlanScript([Plain("SET SHOWPLAN_XML ON")], Plain(text), [Plain("SET SHOWPLAN_XML OFF")]);
        }

        if (!PlannableStatement.Accepts(text))
        {
            return PlannableStatement.Refused;
        }

        return new PlanScript([], Plain(Origin + " " + text), []);
    }

    /// <inheritdoc />
    public PlanNode? Parse(IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<string?>> rows)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0 || columns.Count == 0)
        {
            return null;
        }

        return flavor switch
        {
            PlanFlavor.Sqlite => SqlitePlanReader.Read(columns, rows),
            PlanFlavor.PostgreSql => JsonPlanReader.PostgreSql(Text(rows, 0)),
            PlanFlavor.SqlServer => SqlServerPlanReader.Read(Text(rows, 0)),
            PlanFlavor.DuckDb => JsonPlanReader.DuckDb(Text(rows, columns.Count - 1)),
            _ => MySqlPlanReader.Read(Text(rows, 0)),
        };
    }

    // A long document may come cut in several rows.
    private static string Text(IReadOnlyList<IReadOnlyList<string?>> rows, int column) => string.Concat(rows.Select(r => r[column]));

    private static DatabaseCommand Plain(string text) => new(text, new Dictionary<string, object?>(), 30, true);
}
