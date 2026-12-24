using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

public sealed class SqlFormatterTests
{
    private readonly SqlFormatter _formatter = new();

    private string Apply(string sql, SqlTextTransform transform) => _formatter.Apply("postgresql", sql, transform);

    [Fact]
    public void Format_puts_one_clause_per_line_and_keeps_strings() =>
        Assert.Equal(
            "SELECT id, 'from  where' AS x\nFROM t\nLEFT JOIN u ON u.id = t.id\nWHERE a BETWEEN 1 AND 2\n    AND b = 3\nORDER BY id",
            Apply("select id,   'from  where' as x from t left join u on u.id = t.id where a between 1 and 2 and b = 3 order by id", SqlTextTransform.Format));

    [Fact]
    public void Case_changes_skip_strings_quoted_names_and_comments() =>
        Assert.Equal("SELECT \"Nome\", 'abc' -- abc", Apply("select \"Nome\", 'abc' -- abc", SqlTextTransform.Upper));

    [Theory]
    [InlineData(SqlTextTransform.RemoveSpaces, "select a\nfrom t")]
    [InlineData(SqlTextTransform.TrimStart, "select   a  \nfrom t")]
    [InlineData(SqlTextTransform.TrimEnd, "  select   a\n  from t")]
    public void Space_removal(SqlTextTransform transform, string expected) =>
        Assert.Equal(expected, Apply("  select   a  \n  from t", transform));

    [Fact]
    public void An_unterminated_text_is_left_alone() => Assert.Equal("select 'a", Apply("select 'a", SqlTextTransform.Format));
}
