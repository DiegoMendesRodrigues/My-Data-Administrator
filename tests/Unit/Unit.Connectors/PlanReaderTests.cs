using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational.Plans;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>
/// The plan readers (ADR-MDA-066). The PostgreSQL, MySQL and MariaDB samples follow the documented shape of each server;
/// the integration tests read the plans of real ones.
/// </summary>
public sealed class PlanReaderTests
{
    private static PlanNode? Read(PlanFlavor flavor, string document) =>
        new RelationalPlanProvider(flavor).Parse(["plan"], [[document]]);

    [Fact]
    public void PostgreSql_KeepsTheTreeAndTheNumbers()
    {
        var root = Read(PlanFlavor.PostgreSql, """
            [{"Plan":{"Node Type":"Hash Join","Join Type":"Inner","Total Cost":30.5,"Plan Rows":100,"Hash Cond":"(a.id = b.id)",
              "Plans":[
                {"Node Type":"Seq Scan","Relation Name":"a","Total Cost":10,"Plan Rows":1000,"Filter":"(x > 1)"},
                {"Node Type":"Index Scan","Relation Name":"b","Index Name":"ix_b","Total Cost":8.3,"Plan Rows":1,"Output":["id","n"]}
              ]}}]
            """)!;

        Assert.Equal(("Hash Join (Inner)", 100d, 30.5d), (root.Operation, root.EstimatedRows, root.Cost));
        Assert.Contains(new PlanDetail("Hash Cond", "(a.id = b.id)"), root.Details);
        Assert.Equal(["a", "b"], root.Children.Select(c => c.ObjectName));
        Assert.Equal("ix_b", root.Children[1].IndexName);
        Assert.Contains(new PlanDetail("Output", "id, n"), root.Children[1].Details);
    }

    [Fact]
    public void MySql_FindsTheTablesInsideTheGroupingsAndReadsCostsWrittenAsText()
    {
        var root = Read(PlanFlavor.MySql, """
            {"query_block":{"select_id":1,"cost_info":{"query_cost":"3.50"},
              "ordering_operation":{"using_filesort":true,"nested_loop":[
                {"table":{"table_name":"c","access_type":"ALL","rows_examined_per_scan":10,"cost_info":{"prefix_cost":"1.25"}}},
                {"table":{"table_name":"r","access_type":"eq_ref","key":"PRIMARY","rows_examined_per_scan":1,"used_key_parts":["code"]}}
              ]}}}
            """)!;

        Assert.Equal(("query_block", 3.5d), (root.Operation, root.Cost));
        var loop = Assert.Single(Assert.Single(root.Children).Children);
        Assert.Equal("nested_loop", loop.Operation);
        Assert.Equal(["c", "r"], loop.Children.Select(c => c.ObjectName));
        Assert.Equal(("table (eq_ref)", "PRIMARY", 1d), (loop.Children[1].Operation, loop.Children[1].IndexName, loop.Children[1].EstimatedRows));
    }

    [Fact]
    public void MariaDb_ReadsItsOwnNamesForRowsAndCost()
    {
        var root = Read(PlanFlavor.MariaDb, """
            {"query_block":{"select_id":1,"cost":0.02,"filesort":{"sort_key":"c.id",
              "temporary_table":{"nested_loop":[{"table":{"table_name":"c","access_type":"range","key":"ix","rows":5,"cost":0.01}}]}}}}
            """)!;

        var table = root.Children[0].Children[0].Children[0].Children[0];
        Assert.Equal(("c", "ix", 5d, 0.01d), (table.ObjectName, table.IndexName, table.EstimatedRows, table.Cost));
    }

    [Theory]
    [InlineData(PlanFlavor.PostgreSql, """[{"Plan":{"Node Type":"Seq Scan"}}]""")]
    [InlineData(PlanFlavor.PostgreSql, """[{"Plan":{"Node Type":"Hash","Plan Rows":1,"Plans":[{"Plan Rows":1}]}}]""")]
    [InlineData(PlanFlavor.MySql, """{"query_block":{"table":{"table_name":"c","access_type":"ALL"}}}""")]
    [InlineData(PlanFlavor.MySql, "-> Table scan on c")]
    [InlineData(PlanFlavor.SqlServer, """<!DOCTYPE x [<!ENTITY e "boom">]><RelOp PhysicalOp="&e;" EstimateRows="1"/>""")]
    [InlineData(PlanFlavor.SqlServer, """<ShowPlanXML><RelOp PhysicalOp="Table Scan"/></ShowPlanXML>""")]
    [InlineData(PlanFlavor.DuckDb, """[{"name":"SEQ_SCAN"}]""")]
    public void SomethingMissingGivesNoTreeAtAll(PlanFlavor flavor, string document) => Assert.Null(Read(flavor, document));

    [Theory]
    [InlineData(PlanFlavor.PostgreSql)]
    [InlineData(PlanFlavor.MySql)]
    [InlineData(PlanFlavor.MariaDb)]
    [InlineData(PlanFlavor.Sqlite)]
    [InlineData(PlanFlavor.DuckDb)]
    public void TheEstimatedPlanNeverAsksToRunTheStatement(PlanFlavor flavor)
    {
        var provider = new RelationalPlanProvider(flavor);

        Assert.StartsWith("EXPLAIN", provider.BuildEstimatedPlan("select 1;").Value.Plan.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("ANALYZE", provider.BuildEstimatedPlan("select 1").Value.Plan.Text, StringComparison.OrdinalIgnoreCase);
        Assert.True(provider.BuildEstimatedPlan("ANALYZE DELETE FROM t").IsFailure);
        Assert.True(provider.BuildEstimatedPlan("(analyze) DELETE FROM t").IsFailure);
    }

    [Fact]
    public void MySqlMeasuredTree_IsReadByIndentation()
    {
        const string Answer = """
            -> Nested loop inner join  (cost=4.5 rows=9) (actual time=0.05..0.071 rows=90 loops=1)
                -> Table scan on c  (cost=1.15 rows=9) (actual time=0.03..0.04 rows=9 loops=1)
                -> Single-row index lookup on r using PRIMARY (code=c.region)  (cost=0.26 rows=1) (actual time=0.002..0.003 rows=1 loops=9)
            """;

        var root = new RelationalPlanProvider(PlanFlavor.MySql).Parse(["EXPLAIN"], [[Answer]])!;

        Assert.Equal(("Nested loop inner join", 9d, 90d, 0.071), (root.Operation, root.EstimatedRows!.Value, root.ActualRows!.Value, root.ActualMilliseconds!.Value));
        Assert.Equal(["c", "r"], root.Children.Select(n => n.ObjectName));
        Assert.Equal(("PRIMARY", 9d), (root.Children[1].IndexName, root.Children[1].Loops!.Value));
    }

    [Fact]
    public void SqlServerMeasuredPlan_AddsTheThreads()
    {
        const string Answer = """
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan">
              <RelOp PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="10" EstimatedTotalSubtreeCost="0.1">
                <RunTimeInformation>
                  <RunTimeCountersPerThread Thread="1" ActualRows="30" ActualElapsedms="4" ActualExecutions="1" />
                  <RunTimeCountersPerThread Thread="2" ActualRows="50" ActualElapsedms="7" ActualExecutions="1" />
                </RunTimeInformation>
              </RelOp>
            </ShowPlanXML>
            """;

        var root = new RelationalPlanProvider(PlanFlavor.SqlServer).Parse(["plan"], [[Answer]])!;

        Assert.Equal((40d, 7d, 2d), (root.ActualRows!.Value, root.ActualMilliseconds!.Value, root.Loops!.Value));
    }

    [Theory]
    [InlineData(PlanFlavor.PostgreSql)]
    [InlineData(PlanFlavor.SqlServer)]
    [InlineData(PlanFlavor.MySql)]
    [InlineData(PlanFlavor.MariaDb)]
    [InlineData(PlanFlavor.DuckDb)]
    public void Measuring_RefusesAnOptionInFrontOfTheStatement(PlanFlavor flavor) =>
        Assert.True(new RelationalPlanProvider(flavor).BuildMeasuredPlan("(ANALYZE) DELETE FROM t").IsFailure);

    [Fact]
    public void Sqlite_DoesNotMeasure() => Assert.Null(new RelationalPlanProvider(PlanFlavor.Sqlite).MeasuredOrigin);


    [Theory]
    [InlineData("11.4.2-MariaDB", "ANALYZE FORMAT=JSON select 1")]
    [InlineData("8.4.0", "EXPLAIN ANALYZE select 1")]
    public void ThroughTheMySqlConnector_TheServerSaysHowToMeasure(string version, string expected) =>
        Assert.Equal(expected, new RelationalPlanProvider(PlanFlavor.MySql).ForServer(version).BuildMeasuredPlan("select 1").Value.Plan.Text);


    [Fact]
    public void MariaDbMeasuredTable_TakesItsTimeFromTheTwoParts()
    {
        const string Answer = """
            {"query_block":{"select_id":1,"r_loops":1,"r_total_time_ms":0.5,"nested_loop":[{"table":{"table_name":"admin","access_type":"ALL","rows":1,"loops":1,"r_loops":2,"r_rows":1,"r_table_time_ms":0.006,"r_other_time_ms":0.002}}]}}
            """;

        var root = new RelationalPlanProvider(PlanFlavor.MariaDb).Parse(["ANALYZE"], [[Answer]])!;

        Assert.Equal(0.5, root.ActualMilliseconds);
        Assert.Equal(0.004, root.Children[0].Children[0].ActualMilliseconds!.Value, 6);
    }

}
