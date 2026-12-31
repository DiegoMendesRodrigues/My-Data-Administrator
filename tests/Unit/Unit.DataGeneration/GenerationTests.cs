using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Generation;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Generation;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Engines.DataGeneration;

namespace MyDataAdministrator.UnitTests.DataGeneration;

/// <summary>Determinism, safe values and the plan of a batch (RF-MDA-036, ADR-MDA-077).</summary>
public sealed class GenerationTests
{
    private static readonly ServiceProvider Services = new ServiceCollection().AddMdaDataGeneration().BuildServiceProvider();

    private static SchemaColumn Column(string name, string type = "VARCHAR", int? length = null, bool nullable = false, bool identity = false) =>
        new(name, type, type.ToUpperInvariant() switch
        {
            "INTEGER" => AdminColumnType.Integer,
            "DATE" => AdminColumnType.Date,
            "UUID" => AdminColumnType.Guid,
            _ => AdminColumnType.Text,
        }, length, null, null, nullable, null, identity);

    private static SchemaTable Table(string name, IReadOnlyList<SchemaColumn> columns, string[]? primary = null, params (string Column, string Parent)[] references) => new(
        null, name, columns, primary is null ? null : new SchemaKey(null, primary), [],
        [.. references.Select(r => new SchemaForeignKey(null, [r.Column], null, r.Parent, ["id"], "NO ACTION", "NO ACTION"))], [], []);

    private static SchemaTable Identified(string name, params (string Column, string Parent, bool Nullable)[] references) => Table(
        name,
        [Column("id", "INTEGER", identity: true), Column("label"), .. references.Select(r => Column(r.Column, "INTEGER", nullable: r.Nullable))],
        ["id"],
        [.. references.Select(r => (r.Column, r.Parent))]);

    private static GenerationPlan Plan(IReadOnlyList<SchemaTable> tables, IReadOnlyList<GenerationTableChoice> choices, params (string Table, long Rows)[] existing) =>
        Services.GetRequiredService<IGenerationPlanner>().Plan(
            new SchemaSnapshot("postgresql", null, null, tables, []),
            choices,
            tables.ToDictionary(t => t.Name, t => existing.FirstOrDefault(e => e.Table == t.Name).Rows));

    private static GenerationTableChoice Choose(string name, int rows = 100) => new(null, name, Rows: rows);

    private static List<string> Rows(int seed, int count = 200)
    {
        var columns = new (string Name, string Type, string Generator, bool Unique, int? Length)[]
        {
            ("name", "VARCHAR", GeneratorIds.Name, false, 60), ("email", "VARCHAR", GeneratorIds.Email, true, 80),
            ("cpf", "VARCHAR", GeneratorIds.Cpf, false, 14), ("born", "date", GeneratorIds.Date, false, null),
            ("code", "uuid", GeneratorIds.Uuid, false, null), ("total", "integer", GeneratorIds.Integer, false, null),
            ("short", "VARCHAR", GeneratorIds.Email, true, 16),
        };
        var generator = Services.GetRequiredService<IRowGeneratorFactory>().Create(new RowRecipe(
            "postgresql", "t", seed,
            [.. columns.Select(c => new GeneratedColumn(Column(c.Name, c.Type, c.Length), c.Generator, 0, null, c.Unique, 1))],
            [], [], new HashSet<string>()));
        return [.. Enumerable.Range(0, count).Select(_ => string.Join('|', generator.Next()!.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))))];
    }

    [Fact]
    public void TheSameSeed_GivesTheSameRows_AndAnotherSeedDoesNot()
    {
        Assert.Equal(Rows(42), Rows(42));
        Assert.NotEqual(Rows(42), Rows(43));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Emails_ComeFromTheNameOfTheSameRow(bool split)
    {
        // The e-mail column comes before the names: the order of the columns does not matter.
        static GeneratedColumn Of(string name, string generator) => new(Column(name), generator, 0, null, false, 1);
        var generator = Services.GetRequiredService<IRowGeneratorFactory>().Create(new RowRecipe(
            "postgresql", "t", 1,
            split
                ? [Of("email", GeneratorIds.Email), Of("first_name", GeneratorIds.FirstName), Of("last_name", GeneratorIds.LastName)]
                : [Of("email", GeneratorIds.Email), Of("name", GeneratorIds.Name)],
            [], [], new HashSet<string>()));

        for (var i = 0; i < 200; i++)
        {
            var row = generator.Next()!;
            var words = string.Join(' ', row.Skip(1)).Split(' ');
            var expected = split
                ? Plain((string)row[1]!) + "." + Plain((string)row[2]!)
                : Plain(string.Concat(words.SkipLast(1))) + "." + Plain(words[^1]);
            Assert.Equal(expected + "@example.com", row[0]);
        }

        static string Plain(string text) => new(
            [.. text.Normalize(System.Text.NormalizationForm.FormD).Where(char.IsAsciiLetter).Select(char.ToLowerInvariant)]);
    }

    [Fact]
    public void Emails_AreOfExampleCom_AndDoNotRepeat_EvenInAShortColumn()
    {
        var rows = Rows(1, 2_000).Select(r => r.Split('|')).ToList();

        foreach (var index in new[] { 1, 6 })
        {
            Assert.All(rows, r => Assert.EndsWith("@example.com", r[index], StringComparison.Ordinal));
            Assert.Equal(rows.Count, rows.Select(r => r[index]).Distinct().Count());
        }

        Assert.All(rows, r => Assert.True(r[6].Length <= 16, r[6]));
    }

    [Fact]
    public void Cpf_HasAWrongCheckDigit()
    {
        foreach (var cpf in Rows(7).Select(r => r.Split('|')[2]))
        {
            var digits = cpf.Where(char.IsAsciiDigit).Select(c => c - '0').ToArray();
            Assert.Equal(11, digits.Length);
            Assert.False(Check(digits, 9) == digits[9] && Check(digits, 10) == digits[10], cpf);
        }

        static int Check(int[] digits, int length)
        {
            var sum = digits.Take(length).Select((d, i) => d * (length + 1 - i)).Sum();
            return sum % 11 < 2 ? 0 : 11 - (sum % 11);
        }
    }

    [Fact]
    public void ThreeLevelsOfEmptyTables_AreIncludedAndWrittenParentsFirst()
    {
        var plan = Plan(
            [Identified("customers"), Identified("orders", ("customer_id", "customers", false)), Identified("items", ("order_id", "orders", false))],
            [Choose("items", 1_000)]);

        Assert.Equal(["customers", "orders", "items"], plan.Steps.Select(s => s.Table));
        Assert.Equal([10, 100, 1_000], plan.Steps.Select(s => s.Rows));
        Assert.Equal("orders", plan.Tables.Single(t => t.Name == "customers").IncludedBy);
        Assert.All(plan.Tables, t => Assert.Null(t.Blocked));
    }

    [Fact]
    public void AFilledParent_IsNotIncluded_AndAnOptionalEmptyOneStaysNull()
    {
        var plan = Plan(
            [Identified("customers"), Identified("coupons"), Identified("orders", ("customer_id", "customers", false), ("coupon_id", "coupons", true))],
            [Choose("orders")],
            ("customers", 5));

        var step = Assert.Single(plan.Steps);
        Assert.Equal("orders", step.Table);
        Assert.Contains(plan.Tables.Single().Notes, n => n.Code == "fk.nulled");
    }

    [Fact]
    public void AnExcludedEmptyParent_BlocksTheChild()
    {
        var plan = Plan(
            [Identified("customers"), Identified("orders", ("customer_id", "customers", false))],
            [Choose("orders"), new GenerationTableChoice(null, "customers", Chosen: false, Excluded: true)]);

        Assert.Equal("blocked.reference_excluded", plan.Tables.Single(t => t.Name == "orders").Blocked?.Code);
        Assert.Empty(plan.Steps);
    }

    [Fact]
    public void ANullableCycle_IsWrittenInRounds_AndAMandatoryOneIsBlocked()
    {
        var nullable = Plan(
            [Identified("teams", ("captain_id", "players", true)), Identified("players", ("team_id", "teams", false))],
            [Choose("players")]);
        Assert.All(nullable.Tables, t => Assert.Null(t.Blocked));
        Assert.True(nullable.Steps.Count > 2);

        var mandatory = Plan(
            [Identified("hens", ("egg_id", "eggs", false)), Identified("eggs", ("hen_id", "hens", false))],
            [Choose("hens")]);
        Assert.Contains(mandatory.Tables, t => t.Blocked?.Code == "blocked.cycle_mandatory");
        Assert.Empty(mandatory.Steps);
    }

    // A one-to-one table with an optional reference to itself is written in two rounds, and the keys are set again for the second.
    [Theory]
    [InlineData(6)]
    [InlineData(9)]
    public void KeysThatMayNotRepeat_DoNotRepeatInTheSecondRound(int secondCount)
    {
        var generator = Services.GetRequiredService<IRowGeneratorFactory>().Create(new RowRecipe(
            "postgresql", "profiles", 1, [new GeneratedColumn(Column("customer_id", "INTEGER"), null, 0, null, true, 1)],
            [new GeneratedReference([0], "?")], [0], new HashSet<string>()));
        static List<IReadOnlyList<object?>> Keys(int count) => [.. Enumerable.Range(1, count).Select(i => new object?[] { (long)i })];

        generator.SetKeys(0, Keys(6));
        var written = Enumerable.Range(0, 3).Select(_ => generator.Next()![0]).ToList();
        generator.SetKeys(0, Keys(secondCount));
        while (generator.Next() is { } row)
        {
            written.Add(row[0]);
        }

        Assert.Equal(secondCount, written.Count);
        Assert.Equal(secondCount, written.Distinct().Count());
    }

    [Fact]
    public void OneToOneAndLinkTables_AreCappedToWhatTheKeysAllow()
    {
        var profile = Table("profiles", [Column("customer_id", "INTEGER")], ["customer_id"], ("customer_id", "customers"));
        var oneToOne = Plan([Identified("customers"), profile], [Choose("profiles", 30)], ("customers", 12));
        Assert.Equal(12, oneToOne.Steps.Single().Rows);
        Assert.Contains(oneToOne.Tables.Single().Notes, n => n.Code == "rows.reduced");

        var link = Table(
            "links", [Column("a_id", "INTEGER"), Column("b_id", "INTEGER")], ["a_id", "b_id"], ("a_id", "a"), ("b_id", "b"));
        var capped = Plan([Identified("a"), Identified("b"), link], [Choose("links", 100)], ("a", 3), ("b", 4));
        Assert.Equal(12, capped.Steps.Single().Rows);
    }
}
