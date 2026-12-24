using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

/// <summary>Parameters and variables of scripts (ADR-MDA-067).</summary>
public sealed class SqlParameterServiceTests
{
    private static readonly SqlParameterService Service = new();

    private static string[] Names(string dialect, string sql) =>
        [.. Service.Find(dialect, sql).Select(f => (f.Kind == ScriptFieldKind.Parameter ? ":" : "$") + f.Name)];

    [Fact]
    public void FindsBothKinds_OnceEach_InTheOrderOfTheText() =>
        Assert.Equal(
            ["$tabela", ":id", ":nome"],
            Names("sqlite", "select * from ${tabela} where id = :id or name = :nome or id = :id; select ${tabela}.x"));

    [Theory]
    [InlineData("pgsql", "select '10:30', \"a:b\", ':x ${y}' -- :c ${d}\n/* :e ${f} */")]
    [InlineData("pgsql", "select x::text, a[1:3], a[lo:hi], a[:n] from t")]
    [InlineData("pgsql", "select $$ :a ${b} $$")]
    [InlineData("tsql", "select geometry::STGeomFromText('x', 0), [:a ${b}]")]
    [InlineData("oracle", "create or replace trigger t before insert on x for each row begin :new.id := 1; select :a into b from dual; end;")]
    [InlineData("mysql", "create procedure p() begin select :a; end")]
    [InlineData("sqlite", "select :new.id, :old.id")]
    [InlineData("duckdb", "select {'a': x, 'b':y} from t")]
    [InlineData("mongodb", "{\"find\": \":x ${y}\"}")]
    [InlineData("ansi", "select :a, ${b}")]
    public void IgnoresWhatIsNotAField(string dialect, string sql) => Assert.Empty(Names(dialect, sql));

    [Fact]
    public void AfterARoutine_TheNextBatchAsksAgain() =>
        Assert.Equal([":b"], Names("tsql", "create procedure p as select 1\nGO\nselect :b"));

    [Fact]
    public void Substitute_WritesVariablesOnlyOutsideStrings() =>
        Assert.Equal(
            "select * from app_hml.t where a = '${env}'",
            Service.Substitute("pgsql", "select * from app_${env}.t where a = '${env}'", new Dictionary<string, string> { ["env"] = "hml" }));

    [Theory]
    [InlineData("tsql", "@")]
    [InlineData("oracle", ":")]
    [InlineData("duckdb", "$")]
    public void Bind_UsesTheMarkerOfTheDriver_AndOnlyTheNamesGiven(string dialect, string marker)
    {
        var bound = Service.Bind(dialect, "select :id, :id, :other from t", new Dictionary<string, object?> { ["id"] = 1, ["unused"] = 2 });

        Assert.Equal($"select {marker}id, {marker}id, :other from t", bound.Text);
        Assert.Equal(["id"], bound.Names);
    }
}
