using System.Data;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.UnitTests.Connectors;

public sealed class RelationalCommonTests
{
    [Theory]
    [InlineData("db.example.com", "db.example.com", null)]
    [InlineData(" localhost:5433 ", "localhost", 5433)]
    [InlineData("10.0.0.5:1433", "10.0.0.5", 1433)]
    [InlineData("[::1]:5432", "::1", 5432)]
    [InlineData("[fe80::1]", "fe80::1", null)]
    [InlineData("fe80::1", "fe80::1", null)]
    public void ServerEndpoint_ParsesHostAndPort(string text, string host, int? port)
    {
        Assert.True(ServerEndpoint.TryParse(text, out var endpoint));
        Assert.Equal(new ServerEndpoint(host, port), endpoint);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("host:0")]
    [InlineData("host:70000")]
    [InlineData("host:abc")]
    [InlineData(":5432")]
    [InlineData("host;Password=x")]
    [InlineData("my host")]
    [InlineData("[::1]x")]
    public void ServerEndpoint_RejectsInvalidText(string? text) =>
        Assert.False(ServerEndpoint.TryParse(text, out _));

    [Fact]
    public void ObjectId_RoundTripsEscapedParts()
    {
        var id = RelationalObjectId.Create(DatabaseObjectKind.Column, "my schema", "a/b", "c%d");

        Assert.Equal("column/my%20schema/a%2Fb/c%25d", id.Value);
        Assert.True(RelationalObjectId.TryParse(id.Value, out var parsed));
        Assert.Equal(DatabaseObjectKind.Column, parsed.Kind);
        Assert.Equal(["my schema", "a/b", "c%d"], parsed.Parts);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("table")]
    [InlineData("Table/public/t")]
    [InlineData("nonsense/x")]
    [InlineData("table/%00")]
    [InlineData("\u0000not-an-id")]
    public void ObjectId_RejectsInvalidValues(string? value) =>
        Assert.False(RelationalObjectId.TryParse(value, out _));

    [Theory]
    [InlineData(null, IsolationLevel.Unspecified)]
    [InlineData("read committed", IsolationLevel.ReadCommitted)]
    [InlineData(" SERIALIZABLE ", IsolationLevel.Serializable)]
    public void Provider_ParsesStandardIsolationLevels(string? level, IsolationLevel expected) =>
        Assert.Equal(expected, new TestProvider().ParseIsolationLevel(level).Value);

    [Fact]
    public void Provider_RejectsUnknownIsolationLevel()
    {
        var result = new TestProvider().ParseIsolationLevel("CHAOS");

        Assert.True(result.IsUnsupported);
        Assert.Equal("test.isolation_unsupported", result.Error!.Code);
    }

    [Theory]
    [InlineData("name", "@name")]
    [InlineData("@id", "@id")]
    [InlineData(":id", ":id")]
    public void Provider_PrefixesParameterNames(string name, string expected) =>
        Assert.Equal(expected, new TestProvider().ParameterName(name));

    [Fact]
    public void Provider_FormatsArraysAndKeepsBytes()
    {
        var table = new DataTable();
        table.Columns.Add("a", typeof(object));
        table.Rows.Add(new object[] { new int?[] { 1, null, 3 } });
        table.Rows.Add(new object[] { new byte[] { 1, 2 } });
        table.Rows.Add(new object[] { DBNull.Value });
        using var reader = table.CreateDataReader();
        var provider = new TestProvider();

        reader.Read();
        Assert.Equal("{1,NULL,3}", provider.ReadValue(reader, 0));
        reader.Read();
        Assert.Equal(new byte[] { 1, 2 }, provider.ReadValue(reader, 0));
        reader.Read();
        Assert.Null(provider.ReadValue(reader, 0));
    }

    [Fact]
    public void Identifiers_EscapeTheirQuoteCharacter()
    {
        Assert.Equal("\"a\"\"b\"", SqlIdentifier.DoubleQuoted("a\"b"));
        Assert.Equal("[a]]b]", SqlIdentifier.Bracketed("a]b"));
        Assert.Equal("`a``b`", SqlIdentifier.Backticked("a`b"));
    }

    [Fact]
    public void TypeMapper_PrefersNativeNameAndConverts()
    {
        var mapper = new NativeTypeMapper();

        Assert.Equal("jsonb", mapper.GetDisplayType(typeof(string), "jsonb"));
        Assert.Equal("Int32", mapper.GetDisplayType(typeof(int), null));
        Assert.True(mapper.TryConvertFromProvider(5L, typeof(int?), out var converted));
        Assert.Equal(5, converted);
        Assert.False(mapper.TryConvertFromProvider("x", typeof(int), out _));
        Assert.False(mapper.TryConvertFromProvider(null, typeof(int), out _));
    }

    private sealed class TestProvider() : AdoNetProvider("test", "Test")
    {
        public override MyDataAdministrator.BuildingBlocks.Error MapException(System.Data.Common.DbException exception) =>
            new("test.driver", exception.Message, MyDataAdministrator.BuildingBlocks.ErrorCategory.Provider);
    }
}
