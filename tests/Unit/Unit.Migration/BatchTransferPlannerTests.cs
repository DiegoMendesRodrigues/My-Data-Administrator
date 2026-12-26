using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.Engines.Migration;

namespace MyDataAdministrator.UnitTests.Migration;

/// <summary>Which tables a batch transfer takes, in which units, and what it cannot keep (ADR-MDA-073).</summary>
public sealed class BatchTransferPlannerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class NoChecks : ISqlCheckTranslator
    {
        public string? Translate(string sourceDialect, string targetDialect, string expression, IReadOnlyList<string> columns) => null;
    }

    private static SchemaColumn Id(string name = "id") => new(name, "integer", AdminColumnType.Integer, null, null, null, false, null, false);

    private static SchemaColumn Text(string name, bool nullable = false, int? length = null) =>
        new(name, "text", AdminColumnType.Text, length, null, null, nullable, null, false);

    private static SchemaForeignKey Fk(string column, string table, string schema = "public", string onDelete = "NO ACTION") =>
        new($"fk_{column}_{table}", [column], schema, table, ["id"], onDelete, "NO ACTION");

    private static SchemaTable Table(string name, params SchemaForeignKey[] keys) => new(
        "public", name, [Id(), .. keys.SelectMany(k => k.Columns).Where(c => c != "id").Distinct().Select(c => Id(c))], new SchemaKey($"pk_{name}", ["id"]), [], keys, [], []);

    private static SchemaSnapshot Model(string dialect, params SchemaTable[] tables) => new(dialect, "16.0", "db", tables, []);

    private static Task<BatchPlan> PlanAsync(
        SchemaSnapshot source, SchemaSnapshot target, string[] chosen, Dictionary<string, long>? rows = null, Func<SchemaProbe, long?>? probe = null) =>
        new BatchTransferPlanner(new NoChecks()).PlanAsync(
            new BatchPlanInput(source, target, new BatchTransferRequest(Guid.NewGuid(), Guid.NewGuid(), [.. chosen.Select(c => new BatchTableChoice("public", c))]), rows ?? [], false),
            (p, _) => Task.FromResult(probe is null ? 0L : probe(p)),
            Ct);

    private static string[][] Names(BatchPlan plan) => [.. plan.Units.Select(u => u.Select(t => t.Source.Name).Order().ToArray())];

    [Fact]
    public async Task ReferencedTables_ComeAlong_AndGoFirst_AndACycleIsOneUnit()
    {
        var source = Model("postgresql",
            Table("orders", Fk("customer_id", "customers"), Fk("egg_id", "egg")),
            Table("customers"),
            Table("egg", Fk("hen_id", "hen")),
            Table("hen", Fk("egg_id", "egg")));

        var plan = await PlanAsync(source, Model("postgresql"), ["orders"]);

        var units = Names(plan);
        Assert.Equal(3, units.Length);
        Assert.Contains(units, u => u.SequenceEqual(["egg", "hen"]));
        Assert.Equal(["orders"], units[^1]);
        Assert.Equal("orders", plan.Units.SelectMany(u => u).Single(t => t.Source.Name == "customers").IncludedBy);
        Assert.Equal(["public.customers", "public.egg"], plan.Units[^1][0].DependsOn.Order());
    }

    [Fact]
    public async Task ATargetWithRows_GetsACopyWithAnotherName_AndAnEmptyOneIsUsed()
    {
        var source = Model("postgresql", Table("a"), Table("b"));
        var target = Model("postgresql", Table("a"), Table("b"));

        var plan = await PlanAsync(source, target, ["a", "b"], new Dictionary<string, long> { ["public.a"] = 3, ["public.b"] = 0 });

        var tables = plan.Units.SelectMany(u => u).ToDictionary(t => t.Source.Name);
        Assert.Equal((BatchTableAction.Create, "a_2"), (tables["a"].Action, tables["a"].Target.Name));
        Assert.Equal((BatchTableAction.UseExisting, "b"), (tables["b"].Action, tables["b"].Target.Name));
    }

    [Fact]
    public async Task RowsWithoutAParent_LeaveTheKeyNotValidated_OnPostgreSql_AndWithoutItOnSqlite()
    {
        var source = Model("postgresql", Table("child", Fk("parent_id", "parent")), Table("parent"));

        var postgres = await PlanAsync(source, Model("postgresql"), ["child"], probe: p => p.Kind == SchemaProbeKind.OrphanRows ? 2 : 0);
        var sqlite = await PlanAsync(source, Model("sqlite"), ["child"], probe: p => p.Kind == SchemaProbeKind.OrphanRows ? 2 : 0);

        Assert.True(Assert.Single(postgres.Units.SelectMany(u => u).Single(t => t.Source.Name == "child").ForeignKeys).SkipExisting);
        Assert.Contains(sqlite.Solutions, s => s.Code == "fk.orphans" && s.State == SolutionState.NoEquivalent && s.Number == 2);
    }

    [Theory]
    [InlineData("oracle", true)]
    [InlineData("mysql", false)]
    [InlineData("firebird", false)]
    public async Task OnlySomeTargets_KeepAKeyForNewRowsOnly(string dialect, bool skips)
    {
        var source = Model("postgresql", Table("child", Fk("parent_id", "parent")), Table("parent"));

        var plan = await PlanAsync(source, Model(dialect), ["child"], probe: p => p.Kind == SchemaProbeKind.OrphanRows ? 2 : 0);

        var child = plan.Units.SelectMany(u => u).Single(t => t.Source.Name == "child");
        Assert.Equal(skips, child.ForeignKeys.Any(f => f.SkipExisting));
    }

    [Fact]
    public async Task AMySqlTarget_SizesTextKeys_PrefixesLongIndexes_AndKeepsCase()
    {
        var table = new SchemaTable("public", "t", [Text("code"), Text("note", nullable: true)], new SchemaKey("pk_t", ["code"]), [], [],
            [new SchemaIndex("ix_note", ["note"], false)], []);

        var plan = await PlanAsync(Model("postgresql", table), Model("mysql"), ["t"],
            probe: p => p.Kind == SchemaProbeKind.MaxTextLength ? (p.Columns[0] == "code" ? 40 : 5_000) : p.IgnoreCase ? 1 : 0);

        var planned = plan.Units.Single().Single();
        Assert.Equal(50, planned.Target.Columns.Single(c => c.Name == "code").Length);
        Assert.Contains("code", planned.Create!.CaseSensitiveColumns);
        Assert.Equal(["note"], planned.Indexes.Single().PrefixColumns);
        Assert.Contains(plan.Solutions, s => s.Code == "index.prefix");
    }

    [Fact]
    public async Task ADroppedRule_LeavesTheKeyOut_AndAnEarlierTableIsFoundByItsNewName()
    {
        var source = Model("postgresql", Table("child", Fk("parent_id", "parent")), Table("parent"));
        var target = Model("postgresql", Table("parent_2"));
        var request = new BatchTransferRequest(Guid.NewGuid(), Guid.NewGuid(),
            [new BatchTableChoice("public", "child"), new BatchTableChoice("public", "parent", BatchTableAction.AlreadyTransferred, "parent_2")]);
        async Task<BatchPlan> Plan(BatchTransferRequest r) =>
            await new BatchTransferPlanner(new NoChecks()).PlanAsync(new BatchPlanInput(source, target, r, new Dictionary<string, long>(), false), (_, _) => Task.FromResult<long?>(0), Ct);

        var kept = await Plan(request);
        var dropped = await Plan(request with { DroppedRules = [new BatchDroppedRule("public", "child", BatchRuleKind.ForeignKey, ["parent_id"])] });

        Assert.Equal("parent_2", Assert.Single(Assert.Single(Assert.Single(kept.Units)).ForeignKeys).ForeignKey.ReferencedTable);
        Assert.Empty(Assert.Single(Assert.Single(dropped.Units)).ForeignKeys);
    }

    [Fact]
    public async Task ExistingTablesThatReferToEachOther_AreLeftOut_WithoutTransactionalDdl()
    {
        var egg = Table("egg", Fk("hen_id", "hen"));
        var hen = Table("hen", Fk("egg_id", "egg"));

        var plan = await PlanAsync(Model("postgresql", egg, hen), Model("mysql", egg, hen), ["egg", "hen"]);

        Assert.Empty(plan.Units);
        Assert.All(plan.Blocked, t => Assert.Equal("batch.existing_cycle", t.Blocked));
    }

    [Fact]
    public async Task ADuckDbTarget_DropsTheKeyThatClosesACycle()
    {
        var source = Model("postgresql", Table("egg", Fk("hen_id", "hen")), Table("hen", Fk("egg_id", "egg")));

        var plan = await PlanAsync(source, Model("duckdb"), ["egg", "hen"]);

        Assert.Single(plan.Units);
        Assert.Single(plan.Units[0].SelectMany(t => t.Create!.Table.ForeignKeys));
        Assert.Contains(plan.Solutions, s => s.Code == "fk.no_equivalent");
    }

    [Fact]
    public async Task TextKeysForSqlServer_AreSizedByTheLongestValue_OnBothSides_OrDropped()
    {
        var parent = new SchemaTable("public", "parent", [Text("code")], new SchemaKey("pk_parent", ["code"]), [], [], [], []);
        var child = new SchemaTable("public", "child", [Id(), Text("parent_code")], new SchemaKey("pk_child", ["id"]), [],
            [new SchemaForeignKey("fk", ["parent_code"], "public", "parent", ["code"], "NO ACTION", "NO ACTION")], [], []);
        var source = Model("postgresql", parent, child);

        var fits = await PlanAsync(source, Model("sqlserver"), ["child"], probe: p => p.Kind == SchemaProbeKind.MaxTextLength ? 80 : 0);
        var tooLong = await PlanAsync(source, Model("sqlserver"), ["child"], probe: p => p.Kind == SchemaProbeKind.MaxTextLength ? 2_000 : 0);

        var columns = fits.Units.SelectMany(u => u).SelectMany(t => t.Target.Columns).Where(c => c.PortableType == AdminColumnType.Text).ToList();
        Assert.Equal([100, 100], columns.Select(c => c.Length!.Value));
        Assert.All(fits.Units.SelectMany(u => u), t => Assert.Empty(t.Create!.CaseSensitiveColumns));
        Assert.Contains(tooLong.Solutions, s => s.Code == "key.no_equivalent");
        Assert.Contains(tooLong.Solutions, s => s.Code == "fk.no_equivalent");
    }

    [Fact]
    public async Task KeysThatDifferOnlyInCase_GetACaseSensitiveCollation_OnBothSides()
    {
        var parent = new SchemaTable("public", "parent", [Text("code", length: 20)], new SchemaKey("pk_parent", ["code"]), [], [], [], []);
        var child = new SchemaTable("public", "child", [Id(), Text("parent_code", length: 20)], new SchemaKey("pk_child", ["id"]), [],
            [new SchemaForeignKey("fk", ["parent_code"], "public", "parent", ["code"], "NO ACTION", "NO ACTION")], [], []);

        var plan = await PlanAsync(Model("postgresql", parent, child), Model("sqlserver"), ["child"], probe: p => p.Kind == SchemaProbeKind.DuplicateKeys && p.IgnoreCase ? 1 : 0);

        var sensitive = plan.Units.SelectMany(u => u).ToDictionary(t => t.Source.Name, t => t.Create!.CaseSensitiveColumns);
        Assert.Equal(["code"], sensitive["parent"]);
        Assert.Equal(["parent_code"], sensitive["child"]);
    }

    [Fact]
    public async Task ACascadeThatSqlServerRefuses_BecomesNoAction()
    {
        var source = Model("postgresql", Table("tree", Fk("parent_id", "tree", onDelete: "CASCADE")));

        var plan = await PlanAsync(source, Model("sqlserver"), ["tree"]);

        Assert.Equal("NO ACTION", Assert.Single(plan.Units[0][0].ForeignKeys).ForeignKey.OnDelete);
        Assert.Contains(plan.Solutions, s => s.Code == "fk.no_action");
    }

    [Fact]
    public async Task SpatialColumns_BlockTheTable_UnlessExcluded()
    {
        var table = new SchemaTable("public", "places", [Id(), new SchemaColumn("area", "geometry", null, null, null, null, true, null, false)], null, [], [], [], []);
        var source = Model("postgresql", table);

        var blocked = await PlanAsync(source, Model("postgresql"), ["places"]);
        var without = await new BatchTransferPlanner(new NoChecks()).PlanAsync(
            new BatchPlanInput(source, Model("postgresql"), new BatchTransferRequest(Guid.NewGuid(), Guid.NewGuid(), [new BatchTableChoice("public", "places", ExcludedColumns: ["area"])]), new Dictionary<string, long>(), false),
            (_, _) => Task.FromResult<long?>(0), Ct);

        Assert.Equal("batch.column_not_copyable", Assert.Single(blocked.Blocked).Blocked);
        Assert.Empty(blocked.Units);
        Assert.Equal(["id"], without.Units[0][0].Columns);
    }
}
