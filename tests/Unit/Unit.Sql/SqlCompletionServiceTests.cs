using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

/// <summary>Initial completion (RF-MDA-021).</summary>
public sealed class SqlCompletionServiceTests
{
    private static readonly SqlCompletionService Service = new();

    private static readonly SqlKnownObject[] Known =
    [
        new("main", SqlCompletionKind.Schema, null),
        new("orders", SqlCompletionKind.Table, "main"),
        new("order_items", SqlCompletionKind.Table, "main"),
        new("v_orders", SqlCompletionKind.View, "main"),
        new("id", SqlCompletionKind.Column, "orders", "INTEGER PK"),
        new("total", SqlCompletionKind.Column, "orders", "REAL"),
        new("sku", SqlCompletionKind.Column, "order_items"),
        new("my col", SqlCompletionKind.Column, "orders"),
    ];

    /// <summary>The caret is where the <c>|</c> is in <paramref name="marked"/>.</summary>
    private static (string Text, SqlCompletionContext Context, IReadOnlyList<string> Labels) Run(
        string marked, string dialect = "ansi", IReadOnlyCollection<SqlKnownObject>? known = null)
    {
        var caret = marked.IndexOf('|', StringComparison.Ordinal);
        var text = marked.Remove(caret, 1);
        var context = Service.Analyze(dialect, text, caret);
        var items = Service.Complete(dialect, text, context, known ?? Known);
        return (text, context, [.. items.Select(i => i.Label)]);
    }

    [Fact]
    public void After_FROM_tables_come_before_keywords()
    {
        var (_, context, labels) = Run("SELECT * FROM o|");

        Assert.True(context.ExpectsTable);
        Assert.Equal(1, context.ReplaceLength);
        Assert.Equal(["order_items", "orders"], labels.Take(2).Order());
        Assert.Contains("order", labels);
        Assert.True(labels.ToList().IndexOf("orders") < labels.ToList().IndexOf("order"));
    }

    [Fact]
    public void Elsewhere_keywords_come_first_and_objects_follow()
    {
        var (_, _, labels) = Run("SELECT 1 WHERE o|");

        Assert.True(labels.ToList().IndexOf("or") < labels.ToList().IndexOf("orders"));
        Assert.Contains("orders", labels);
    }

    [Fact]
    public void Lowercase_prefix_gets_lowercase_keywords()
    {
        var (_, _, labels) = Run("sel|");

        Assert.Contains("select", labels);
        Assert.DoesNotContain("SELECT", labels);
    }

    [Fact]
    public void After_a_dot_only_the_children_of_that_name_are_offered()
    {
        var (_, context, labels) = Run("SELECT orders.| FROM orders");

        Assert.Equal("orders", context.Qualifier);
        Assert.Equal(["id", "my col", "total"], labels);
    }

    [Fact]
    public void Dot_completion_filters_by_prefix_and_ignores_case()
    {
        var (_, _, labels) = Run("SELECT ORDERS.to| FROM orders");

        Assert.Equal(["total"], labels);
    }

    [Theory]
    [InlineData("ansi", "SELECT \"orders\".|", "orders")]
    [InlineData("tsql", "SELECT [orders].|", "orders")]
    [InlineData("mysql", "SELECT `orders`.|", "orders")]
    public void Quoted_qualifier_is_read_without_quotes(string dialect, string marked, string expected) =>
        Assert.Equal(expected, Run(marked, dialect).Context.Qualifier);

    [Theory]
    [InlineData("tsql", "[my col]")]
    [InlineData("mysql", "`my col`")]
    [InlineData("pgsql", "\"my col\"")]
    public void Names_that_are_not_plain_identifiers_are_quoted_the_way_the_dialect_does(string dialect, string expected)
    {
        var caret = "SELECT orders.".Length;
        var context = Service.Analyze(dialect, "SELECT orders.", caret);

        var item = Service.Complete(dialect, "SELECT orders.", context, Known).Single(i => i.Label == "my col");

        Assert.Equal(expected, item.InsertText);
    }

    [Theory]
    [InlineData("SELECT 'abc|")]
    [InlineData("SELECT 'a' + 'b|c'")]
    [InlineData("SELECT 1 -- note ord|")]
    [InlineData("SELECT 1 /* ord| */")]
    [InlineData("SELECT \"ord|")]
    [InlineData("SELECT $$ ord|")]
    public void Nothing_is_offered_inside_strings_comments_or_quoted_names(string marked)
    {
        var (_, context, labels) = Run(marked, "pgsql");

        Assert.False(context.CanComplete);
        Assert.Empty(labels);
    }

    [Fact]
    public void Completion_resumes_after_a_comment_or_string_is_closed()
    {
        Assert.True(Run("SELECT 'a' /* x */ o|").Context.CanComplete);
        Assert.True(Run("SELECT 1 -- note\nSELECT o|").Context.CanComplete);
        Assert.True(Run("SELECT 1 # note\nSELECT o|", "mysql").Context.CanComplete);
        Assert.False(Run("SELECT 1 # note o|", "mysql").Context.CanComplete);
    }

    [Fact]
    public void Limit_caps_the_list()
    {
        var text = "";
        var context = Service.Analyze("ansi", text, 0);

        Assert.Equal(5, Service.Complete("ansi", text, context, Known, limit: 5).Count);
    }

    [Fact]
    public void Ten_thousand_identifiers_in_a_large_script_answer_at_once()
    {
        var known = Enumerable.Range(0, 10_000)
            .Select(i => new SqlKnownObject($"table_{i:D5}", SqlCompletionKind.Table, "main"))
            .ToArray();
        var text = string.Concat(Enumerable.Repeat("SELECT a, b FROM t WHERE x = 'y';\n", 5000)) + "SELECT * FROM table_0";
        Service.Complete("pgsql", "SELECT 1 FROM t", Service.Analyze("pgsql", "SELECT 1 FROM t", 15), known); // warm up

        var watch = Stopwatch.StartNew();
        var context = Service.Analyze("pgsql", text, text.Length);
        var items = Service.Complete("pgsql", text, context, known);
        watch.Stop();

        Assert.Equal(200, items.Count);
        // Usually a few milliseconds; the bound catches reading the whole script or quadratic work, not a busy machine.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"Completion took {watch.ElapsedMilliseconds} ms.");
    }
}
