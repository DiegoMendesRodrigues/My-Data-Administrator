using MyDataAdministrator.Application.Common;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The name shown in confirmations is the one the person knows, not the escaped id.</summary>
public sealed class ObjectNamesTests
{
    [Theory]
    [InlineData("table/dbo/Meu%20Pedido", "dbo.Meu Pedido")]
    [InlineData("table/main/a%2Fb", "main.a/b")]
    [InlineData("orders", "orders")]
    public void Of_ShowsTheRealName(string objectId, string expected) => Assert.Equal(expected, ObjectNames.Of(objectId));
}
