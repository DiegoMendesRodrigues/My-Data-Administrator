using MyDataAdministrator.Connectors.DuckDb;

namespace MyDataAdministrator.IntegrationTests.DuckDb;

public sealed class DuckDbServerTests
{
    [Theory]
    [InlineData("SELECT * FROM t WHERE a = $a AND b = $b_2", "SELECT * FROM t WHERE a = @a AND b = @b_2")]
    [InlineData("SELECT '$a', \"$b\", $$ $c $$ -- $d\nFROM t WHERE e = $e /* $f */", "SELECT '$a', \"$b\", $$ $c $$ -- $d\nFROM t WHERE e = @e /* $f */")]
    public void Rewrite_ChangesOnlyTheParameters(string text, string expected) => Assert.Equal(expected, DuckDbServerConnection.Rewrite(text));
}
