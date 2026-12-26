using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

/// <summary>A CHECK goes to another dialect only when it is built from a few known tokens (ADR-MDA-073).</summary>
public sealed class SqlCheckTranslatorTests
{
    private static readonly ISqlCheckTranslator Translator = new ServiceCollection().AddMdaSql().BuildServiceProvider().GetRequiredService<ISqlCheckTranslator>();

    [Theory]
    [InlineData("postgresql", "sqlite", "age > 0 AND age <= 150", "\"age\" > 0 AND \"age\" <= 150")]
    [InlineData("sqlite", "sqlserver", "state IN ('a', 'b''c')", "[state] IN (N'a', N'b''c')")]
    [InlineData("sqlserver", "postgresql", "([age]>=(-1.5) OR [state] IS NOT NULL)", "(\"age\" >= (-1.5) OR \"state\" IS NOT NULL)")]
    [InlineData("postgresql", "duckdb", "\"age\" != 3", "\"age\" <> 3")]
    [InlineData("postgresql", "mysql", "age > 0 AND \"state\" = 'a'", "`age` > 0 AND `state` = 'a'")]
    [InlineData("sqlserver", "mariadb", "[age] > 0", "`age` > 0")]
    public void SimpleExpressions_AreRewritten(string source, string target, string expression, string expected) =>
        Assert.Equal(expected, Translator.Translate(source, target, expression, ["age", "state"]));

    [Theory]
    [InlineData("length(state) > 0")]
    [InlineData("state::text = 'a'")]
    [InlineData("age + 1 > 0")]
    [InlineData("other > 0")]
    [InlineData("state = 'a\\'")]
    [InlineData("age > 0x1F")]
    [InlineData("age > 0); DROP TABLE t; --")]
    [InlineData("(age > 0")]
    [InlineData("state = 'open")]
    [InlineData("")]
    public void Anything_Else_IsRefused(string expression) =>
        Assert.Null(Translator.Translate("postgresql", "sqlite", expression, ["age", "state"]));
}
