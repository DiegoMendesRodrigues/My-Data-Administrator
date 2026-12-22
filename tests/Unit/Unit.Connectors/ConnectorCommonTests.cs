using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>What the connectors that are not relational share.</summary>
public sealed class ConnectorCommonTests
{
    [Theory]
    [InlineData("db.example.com", "db.example.com", 6379)]
    [InlineData("db.example.com:7000", "db.example.com", 7000)]
    [InlineData("redis_1", "redis_1", 6379)]
    [InlineData("10.0.0.1:65535", "10.0.0.1", 65535)]
    public void HostAddress_AcceptsAHostWithAnOptionalPort(string text, string host, int port)
    {
        Assert.True(HostAddress.TryParse(text, 6379, out var parsedHost, out var parsedPort));
        Assert.Equal(host, parsedHost);
        Assert.Equal(port, parsedPort);
    }

    [Theory]
    [InlineData("")]
    [InlineData(":6379")]
    [InlineData("host:")]
    [InlineData("host:0")]
    [InlineData("host:65536")]
    [InlineData("host:-1")]
    [InlineData("http://host")]
    [InlineData("user:secret@host")]
    [InlineData("host/path")]
    [InlineData("bad host")]
    public void HostAddress_RefusesAnythingElse(string text) =>
        Assert.False(HostAddress.TryParse(text, 6379, out _, out _));

    [Fact]
    public void TabulateObjects_KeepsTheOrderOfFirstAppearance_WithTheIdFirst()
    {
        // More than 16 fields: an unstable sort would shuffle them.
        var fields = Enumerable.Range(0, 40).Select(i => $"f{i}").ToArray();
        var json = "{" + string.Join(",", fields.Select(f => $"\"{f}\":1")) + ",\"_id\":\"a\"}";

        var (columns, rows) = JsonTable.TabulateObjects([Parse(json)], "_id");

        Assert.Equal(["_id", .. fields], columns.Select(c => c.Name));
        Assert.Equal("a", Assert.Single(rows)[0]);
    }

    [Fact]
    public void TabulateObjects_ShowsAFieldOfMixedTypesAsText_AndSkipsWhatIsNotAnObject()
    {
        var (columns, rows) = JsonTable.TabulateObjects([Parse("{\"v\":1.5}"), Parse("7"), Parse("{\"v\":\"x\"}"), Parse("{\"v\":null}")], "id");

        var column = Assert.Single(columns);
        Assert.Equal("mixed", column.ProviderType);
        Assert.Equal(typeof(string), column.ClrType);
        Assert.Equal(["1.5", "x", null], rows.Select(r => r[0]));
    }

    [Fact]
    public void TabulateObjects_KeepsLargeIntegersExact_AndAColumnWithAFractionAsDouble()
    {
        var (columns, rows) = JsonTable.TabulateObjects(
            [Parse("{\"n\":9007199254740993,\"price\":10}"), Parse("{\"n\":1,\"price\":12.5}")], "id");

        Assert.Equal([typeof(long), typeof(double)], columns.Select(c => c.ClrType));
        Assert.Equal([9007199254740993L, 1L], rows.Select(r => r[0]));
        Assert.Equal([10d, 12.5d], rows.Select(r => r[1]));
    }

    [Fact]
    public void Tabulate_ShowsPlainValuesInOneColumn()
    {
        var (columns, rows) = JsonTable.Tabulate([Parse("1"), Parse("2")], "id");

        Assert.Equal("value", Assert.Single(columns).Name);
        Assert.Equal([1L, 2L], rows.Select(r => r[0]));
    }

    [Theory]
    [InlineData(null, "no details")]
    [InlineData("  ", "no details")]
    [InlineData("short", "short")]
    public void ErrorText_NeverIsEmpty(string? text, string expected) => Assert.Equal(expected, ErrorText.Limit(text));

    [Fact]
    public void ErrorText_CutsALongText() => Assert.Equal(300, ErrorText.Limit(new string('x', 301)).Length);

    [Fact]
    public async Task Collect_StopsAtTheLimit_AndKeepsAFailure()
    {
        var limited = await RowPipeline.CollectAsync(ThreeRows, 2);
        var failed = await RowPipeline.CollectAsync((_, _) => Task.FromResult<Result<Unit>>(Error.Validation("x.y", "No.")), 2);
        var cancelled = await RowPipeline.CollectAsync((_, _) => Task.FromResult(Result<Unit>.Cancelled()), 2);

        var rows = new List<object?>();
        await foreach (var row in limited.Value.ResultSets[0].Rows)
        {
            rows.Add(row[0]);
        }

        Assert.Equal([0, 1], rows);
        Assert.Equal("x.y", failed.Error!.Code);
        Assert.True(cancelled.IsCancelled);
    }

    private static async Task<Result<Unit>> ThreeRows(Func<List<ColumnDefinition>, Task> begin, Func<IReadOnlyList<object?>, Task<bool>> onRow)
    {
        await begin([new ColumnDefinition("n", "int", typeof(int), false)]);
        for (var i = 0; i < 3 && await onRow([i]); i++)
        {
        }

        return Result.Success();
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
