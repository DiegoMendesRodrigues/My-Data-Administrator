using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>SQL literals of the INSERT export, per dialect (ADR-MDA-019).</summary>
public sealed class SqlLiteralFormatterTests
{
    private static string Format(BrowseDialect dialect, object? value, out string? warning) =>
        new SqlLiteralFormatter(dialect).FormatLiteral(value, out warning);

    private static string Format(BrowseDialect dialect, object? value) => Format(dialect, value, out _);

    [Fact]
    public void Strings_DoubleTheQuote_AndOnlyMySqlFamilyDoublesTheBackslash()
    {
        Assert.Equal("'o''k\\x'", Format(BrowseDialect.PostgreSql, "o'k\\x"));
        Assert.Equal("'o''k\\x'", Format(BrowseDialect.Sqlite, "o'k\\x"));
        Assert.Equal("'o''k\\x'", Format(BrowseDialect.DuckDb, "o'k\\x"));
        Assert.Equal("N'o''k\\x'", Format(BrowseDialect.SqlServer, "o'k\\x"));
        Assert.Equal("'o''k\\\\x'", Format(BrowseDialect.MySql, "o'k\\x"));
    }

    [Fact]
    public void Null_IsNull_InEveryDialect()
    {
        foreach (var dialect in new[] { BrowseDialect.Sqlite, BrowseDialect.PostgreSql, BrowseDialect.DuckDb, BrowseDialect.SqlServer, BrowseDialect.MySql })
        {
            Assert.Equal("NULL", Format(dialect, null));
            Assert.Equal("NULL", Format(dialect, DBNull.Value));
        }
    }

    [Fact]
    public void Booleans_AreIntegersWhereTheDialectHasNoBooleanLiteral()
    {
        Assert.Equal("1", Format(BrowseDialect.Sqlite, true));
        Assert.Equal("0", Format(BrowseDialect.SqlServer, false));
        Assert.Equal("TRUE", Format(BrowseDialect.PostgreSql, true));
        Assert.Equal("FALSE", Format(BrowseDialect.DuckDb, false));
        Assert.Equal("TRUE", Format(BrowseDialect.MySql, true));
    }

    [Fact]
    public void Bytes_FollowTheDialect()
    {
        byte[] bytes = [0x0A, 0xFF];
        Assert.Equal("X'0AFF'", Format(BrowseDialect.Sqlite, bytes));
        Assert.Equal("X'0AFF'", Format(BrowseDialect.MySql, bytes));
        Assert.Equal("0x0AFF", Format(BrowseDialect.SqlServer, bytes));
        Assert.Equal("'\\x0AFF'::bytea", Format(BrowseDialect.PostgreSql, bytes));
        Assert.Equal("'\\x0AFF'::BLOB", Format(BrowseDialect.DuckDb, bytes));
        Assert.Equal("0x", Format(BrowseDialect.SqlServer, Array.Empty<byte>()));
    }

    [Fact]
    public void Numbers_UseTheInvariantCulture_AndKeepTheirPrecision()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("pt-BR");
        try
        {
            Assert.Equal("1234.5600", Format(BrowseDialect.PostgreSql, 1234.5600m));
            Assert.Equal("0.30000000000000004", Format(BrowseDialect.Sqlite, 0.1 + 0.2));
            Assert.Equal("-9223372036854775808", Format(BrowseDialect.MySql, long.MinValue));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void NonFiniteNumbers_BecomeNull_WithAWarning()
    {
        Assert.Equal("NULL", Format(BrowseDialect.PostgreSql, double.NaN, out var warning));
        Assert.Equal("non_finite_number", warning);
    }

    [Fact]
    public void DatesAreIso8601_AndMySqlDropsTheOffsetWithAWarning()
    {
        var local = new DateTimeOffset(2026, 12, 20, 8, 30, 0, TimeSpan.FromHours(-3));
        Assert.Equal("'2026-12-20T08:30:00-03:00'", Format(BrowseDialect.PostgreSql, local, out var postgresWarning));
        Assert.Null(postgresWarning);
        Assert.Equal("'2026-12-20T11:30:00'", Format(BrowseDialect.MySql, local, out var mySqlWarning));
        Assert.Equal("offset_converted_to_utc", mySqlWarning);
        Assert.Equal("'2026-12-20T08:30:00.5'", Format(BrowseDialect.SqlServer, new DateTime(2026, 12, 20, 8, 30, 0, 500)));
        Assert.Equal("'2026-12-20'", Format(BrowseDialect.DuckDb, new DateOnly(2026, 12, 20)));
        Assert.Equal("'0d93f2a1-0000-0000-0000-000000000001'", Format(BrowseDialect.Sqlite, Guid.Parse("0d93f2a1-0000-0000-0000-000000000001")));
    }

    [Fact]
    public void UnknownTypes_BecomeText_WithAWarning()
    {
        Assert.Equal("'System.Int32[]'", Format(BrowseDialect.PostgreSql, new[] { 1 }, out var warning));
        Assert.Equal("unsupported_type", warning);
    }

    [Fact]
    public void ObjectNames_AreQuotedPerPart_OnlyForTablesAndViews()
    {
        var formatter = new SqlLiteralFormatter(BrowseDialect.SqlServer);
        var table = RelationalObjectId.Create(DatabaseObjectKind.Table, "dbo", "it]ems").Value;
        var column = RelationalObjectId.Create(DatabaseObjectKind.Column, "dbo", "items", "id").Value;

        Assert.Equal("[dbo].[it]]ems]", formatter.QuoteObject(table));
        Assert.Null(formatter.QuoteObject(column));
        Assert.Null(formatter.QuoteObject("garbage"));
        Assert.Equal("`a``b`", new SqlLiteralFormatter(BrowseDialect.MySql).QuoteIdentifier("a`b"));
    }

    [Fact]
    public void ReadAll_HasNoPaging_AndKeepsFiltersAndTheOrder()
    {
        var table = RelationalObjectId.Create(DatabaseObjectKind.Table, "public", "items").Value;
        BrowseColumn[] columns = [new("id", true, BrowseValueKind.Integer), new("name", false, BrowseValueKind.Text)];
        var result = new RelationalBrowseBuilder(BrowseDialect.PostgreSql).BuildReadAllCommand(new DataPageQuery(
            table, columns, [new BrowseSort("name", true)], [new BrowseFilter("id", BrowseOperator.Greater, 5L)], 1, [3L], 40));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.DoesNotContain("LIMIT", result.Value.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("OFFSET", result.Value.Text, StringComparison.Ordinal);
        Assert.Contains("WHERE \"id\" > @p0", result.Value.Text, StringComparison.Ordinal);
        Assert.EndsWith("ORDER BY \"name\" DESC, \"id\"", result.Value.Text, StringComparison.Ordinal);
        Assert.Single(result.Value.Parameters);
    }
}
