using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

public sealed class SqlSnippetCatalogTests
{
    private readonly SqlSnippetCatalog _catalog = new();

    private string Body(string dialect, string abbreviation) => _catalog.BuiltIn(dialect).Single(s => s.Abbreviation == abbreviation).Body;

    [Theory]
    [InlineData(SqlDialectIds.PgSql, "LIMIT 100")]
    [InlineData(SqlDialectIds.TSql, "SELECT TOP (100)")]
    [InlineData(SqlDialectIds.Firebird, "SELECT FIRST 100")]
    [InlineData(SqlDialectIds.Oracle, "FETCH FIRST 100 ROWS ONLY")]
    public void TheRowLimitFollowsTheDialect(string dialect, string expected) => Assert.Contains(expected, Body(dialect, "sel"), StringComparison.Ordinal);

    [Fact]
    public void UpdateAndDeleteComeWithAWhere()
    {
        Assert.Contains("WHERE ${condicao}", Body(SqlDialectIds.Ansi, "upd"), StringComparison.Ordinal);
        Assert.Contains("WHERE ${condicao}", Body(SqlDialectIds.Ansi, "del"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SqlDialectIds.MongoDb)]
    [InlineData(SqlDialectIds.Redis)]
    public void TheDialectsThatAreNotSqlHaveNone(string dialect) => Assert.Empty(_catalog.BuiltIn(dialect));

    [Fact]
    public void ParsingSeparatesTextFieldsAndOneCaret()
    {
        var parts = _catalog.Parse("a ${x}\r\n${cursor}b${x}${cursor} $1 ${}");

        Assert.Equal(
            [
                new(SqlSnippetPartKind.Text, "a "),
                new(SqlSnippetPartKind.Field, "x"),
                new(SqlSnippetPartKind.Text, "\n"),
                new(SqlSnippetPartKind.Caret, string.Empty),
                new(SqlSnippetPartKind.Text, "b"),
                new(SqlSnippetPartKind.Field, "x"),
                new(SqlSnippetPartKind.Text, " $1 ${}"),
            ],
            parts);
    }
}
