using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Engines.Modeling;

namespace MyDataAdministrator.UnitTests.Modeling;

/// <summary>The model file is deterministic and versioned (ADR-MDA-025).</summary>
public sealed class SchemaModelSerializerTests
{
    private static readonly SchemaModelSerializer Serializer = new();

    private static SchemaSnapshot Sample() => new(
        "postgresql",
        "16.2",
        "shop",
        [
            Table("public", "orders"),
            Table("public", "customers"),
        ],
        [new("schema.partial_index", "A partial index is read without its condition.", "public.orders.ix")]);

    private static SchemaTable Table(string schema, string name) => new(
        schema,
        name,
        [
            new("id", "integer", AdminColumnType.Integer, null, null, null, false, null, true),
            new("total", "numeric(10,2)", AdminColumnType.Decimal, null, 10, 2, true, "0", false),
        ],
        new SchemaKey("pk", ["id"]),
        [new SchemaKey("uq", ["total"])],
        [new SchemaForeignKey("fk", ["id"], "public", "customers", ["id"], "CASCADE", "NO ACTION")],
        [new SchemaIndex("ix", ["total"], false)],
        [new SchemaCheck("ck", "(total >= 0)")]);

    [Fact]
    public void RoundTrip_GivesTheSameSnapshot_WithTablesOrdered()
    {
        var text = Serializer.Serialize(Sample());

        var read = Serializer.Deserialize(text);

        Assert.True(read.IsSuccess);
        Assert.Equal(["customers", "orders"], read.Value.Tables.Select(t => t.Name));
        Assert.Equal("postgresql", read.Value.Dialect);
        Assert.Equal(AdminColumnType.Decimal, read.Value.Tables[0].Columns[1].PortableType);
        Assert.Equal("CASCADE", read.Value.Tables[0].ForeignKeys[0].OnDelete);
        Assert.Single(read.Value.Warnings);
    }

    [Fact]
    public void Serialize_IsDeterministic_UsesLineFeedsAndLeavesNullsOut()
    {
        var first = Serializer.Serialize(Sample());
        var second = Serializer.Serialize(Sample() with { Tables = [.. Sample().Tables.Reverse()] });

        Assert.Equal(first, second);
        Assert.DoesNotContain('\r', first);
        Assert.EndsWith("}\n", first, StringComparison.Ordinal);
        Assert.DoesNotContain("null", first, StringComparison.Ordinal);
        Assert.Contains("\"formatVersion\": 1", first, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"formatVersion\":1,\"kind\":\"other\",\"model\":{\"dialect\":\"sqlite\"}}")]
    [InlineData("{\"formatVersion\":1,\"kind\":\"mda-physical-model\",\"model\":{\"dialect\":\"\"}}")]
    public void Deserialize_RejectsWhatIsNotAModel(string text)
    {
        var read = Serializer.Deserialize(text);

        Assert.True(read.IsFailure);
        Assert.Equal("model.invalid", read.Error!.Code);
    }

    [Fact]
    public void Deserialize_RejectsAnotherFormatVersion()
    {
        var read = Serializer.Deserialize("{\"formatVersion\":2,\"kind\":\"mda-physical-model\",\"model\":{\"dialect\":\"sqlite\"}}");

        Assert.True(read.IsFailure);
        Assert.Equal("model.format_unsupported", read.Error!.Code);
    }

    [Fact]
    public void Deserialize_FillsTheListsAFileLeftOut()
    {
        var read = Serializer.Deserialize("{\"formatVersion\":1,\"kind\":\"mda-physical-model\",\"model\":{\"dialect\":\"sqlite\",\"tables\":[{\"name\":\"t\"}]}}");

        Assert.True(read.IsSuccess);
        var table = Assert.Single(read.Value.Tables);
        Assert.Empty(table.Columns);
        Assert.Empty(table.ForeignKeys);
        Assert.Empty(read.Value.Warnings);
    }

    [Fact]
    public void TheFileNeverCarriesAnAddressOrCredential()
    {
        var text = Serializer.Serialize(Sample());

        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("host", text, StringComparison.OrdinalIgnoreCase);
    }
}
