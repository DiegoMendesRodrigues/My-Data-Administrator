using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Engines.Migration;

namespace MyDataAdministrator.UnitTests.Migration;

/// <summary>Comparison of two structures (RF-MDA-042, ADR-MDA-026): what differs, what is destructive, what cannot be verified, and the order of the plan.</summary>
public sealed class SchemaComparerTests
{
    private static SchemaColumn Col(string name, string native, AdminColumnType? portable = AdminColumnType.Integer, bool nullable = true, string? defaultValue = null, bool identity = false, int? length = null, int? precision = null, int? scale = null) =>
        new(name, native, portable, length, precision, scale, nullable, defaultValue, identity);

    private static SchemaTable Table(string name, SchemaColumn[]? columns = null, SchemaKey? key = null, SchemaKey[]? uniques = null, SchemaForeignKey[]? foreignKeys = null, SchemaIndex[]? indexes = null, SchemaCheck[]? checks = null, string? schema = null) =>
        new(schema, name, columns ?? [Col("id", "integer", nullable: false)], key, uniques ?? [], foreignKeys ?? [], indexes ?? [], checks ?? []);

    private static SchemaSnapshot Snap(string dialect, params SchemaTable[] tables) => new(dialect, null, null, tables, []);

    private static SchemaComparison Compare(SchemaSnapshot desired, SchemaSnapshot current) => new SchemaPlanner().Compare(desired, current);

    private static string[] Codes(SchemaComparison comparison) => [.. comparison.Differences.Select(d => d.Code)];

    private static T Change<T>(SchemaComparison comparison) where T : ISchemaChange => comparison.Plan.Changes.OfType<T>().Single();

    [Fact]
    public void TheSameStructure_HasNoDifferencesAndNoChanges()
    {
        var table = Table("t", [Col("id", "integer", nullable: false), Col("name", "varchar(80)", AdminColumnType.Text, length: 80)], new SchemaKey("pk", ["id"]),
            [new SchemaKey("uq", ["name"])], indexes: [new SchemaIndex("ix", ["name"], false)], checks: [new SchemaCheck("ck", "(id > 0)")]);

        var comparison = Compare(Snap("postgresql", table), Snap("postgresql", table));

        Assert.Empty(comparison.Differences);
        Assert.Empty(comparison.Plan.Changes);
    }

    [Fact]
    public void ATableOnlyInTheDesiredIsCreated_AndOnlyInTheCurrentIsDropped_Destructively()
    {
        var comparison = Compare(Snap("postgresql", Table("new_one")), Snap("postgresql", Table("old_one")));

        Assert.Equal(["table.drop", "table.add"], Codes(comparison));
        Assert.True(comparison.Differences.Single(d => d.Code == "table.drop").Destructive);
        Assert.False(comparison.Differences.Single(d => d.Code == "table.add").Destructive);
        Assert.Equal(["DropTableChange", "CreateTableChange"], comparison.Plan.Changes.Select(c => c.GetType().Name));
    }

    [Fact]
    public void KeepingTheExtraTables_DropsNothing_AndStillCreates()
    {
        var comparison = new SchemaPlanner().Compare(Snap("postgresql", Table("new_one")), Snap("postgresql", Table("old_one")), keepExtraTables: true);

        Assert.Equal(["table.add"], Codes(comparison));
        Assert.Equal(["CreateTableChange"], comparison.Plan.Changes.Select(c => c.GetType().Name));
    }

    [Fact]
    public void TableNamesMatchWithoutCase_AndDefaultSchemasMatchEachOther()
    {
        var comparison = Compare(Snap("sqlserver", Table("Customers", schema: "dbo")), Snap("postgresql", Table("customers", schema: "public")));

        Assert.DoesNotContain("table.add", Codes(comparison));
        Assert.DoesNotContain("table.drop", Codes(comparison));
        Assert.Empty(comparison.Plan.Changes);
    }

    [Fact]
    public void AColumnIsAddedDroppedAndAltered()
    {
        var desired = Table("t", [Col("id", "integer", nullable: false), Col("added", "text", AdminColumnType.Text), Col("changed", "text", AdminColumnType.Text)]);
        var current = Table("t", [Col("id", "integer", nullable: false), Col("gone", "integer"), Col("changed", "integer")]);

        var comparison = Compare(Snap("postgresql", desired), Snap("postgresql", current));

        Assert.Equal(["column.add", "column.alter", "column.drop"], Codes(comparison).OrderBy(c => c, StringComparer.Ordinal));
        Assert.Equal("added", Change<AddColumnChange>(comparison).Column.Name);
        Assert.Equal("gone", Change<DropColumnChange>(comparison).Column.Name);
        var alter = Change<AlterColumnChange>(comparison);
        Assert.Equal(("integer", "text"), (alter.Before.NativeType, alter.After.NativeType));
        Assert.True(alter.Destructive);
    }

    [Theory]
    [InlineData("integer", AdminColumnType.Integer, null, "bigint", AdminColumnType.BigInteger, null, false)]
    [InlineData("varchar(50)", AdminColumnType.Text, 50, "varchar(80)", AdminColumnType.Text, 80, false)]
    [InlineData("varchar(80)", AdminColumnType.Text, 80, "varchar(50)", AdminColumnType.Text, 50, true)]
    [InlineData("varchar(80)", AdminColumnType.Text, 80, "text", AdminColumnType.Text, null, false)]
    [InlineData("text", AdminColumnType.Text, null, "varchar(80)", AdminColumnType.Text, 80, true)]
    [InlineData("bigint", AdminColumnType.BigInteger, null, "integer", AdminColumnType.Integer, null, true)]
    [InlineData("integer", AdminColumnType.Integer, null, "text", AdminColumnType.Text, null, true)]
    public void ATypeChangeIsDestructiveOnlyWhenItDoesNotWiden(string from, AdminColumnType fromType, int? fromLength, string to, AdminColumnType toType, int? toLength, bool destructive)
    {
        var current = Table("t", [Col("c", from, fromType, length: fromLength)]);
        var desired = Table("t", [Col("c", to, toType, length: toLength)]);

        var comparison = Compare(Snap("postgresql", desired), Snap("postgresql", current));

        var alter = Change<AlterColumnChange>(comparison);
        Assert.Equal(destructive, alter.Destructive);
        Assert.Equal(destructive, comparison.Differences.Single().Destructive);
    }

    [Fact]
    public void BecomingNotNull_IsDestructive_AndBecomingNullIsNot()
    {
        var nullable = Table("t", [Col("c", "integer")]);
        var notNull = Table("t", [Col("c", "integer", nullable: false)]);

        Assert.True(Change<AlterColumnChange>(Compare(Snap("postgresql", notNull), Snap("postgresql", nullable))).Destructive);
        Assert.False(Change<AlterColumnChange>(Compare(Snap("postgresql", nullable), Snap("postgresql", notNull))).Destructive);
    }

    [Fact]
    public void ANewNotNullColumnWithoutADefault_IsFlaggedDestructive()
    {
        var current = Table("t");
        var risky = Table("t", [Col("id", "integer", nullable: false), Col("c", "integer", nullable: false)]);
        var safe = Table("t", [Col("id", "integer", nullable: false), Col("c", "integer", nullable: false, defaultValue: "0")]);

        Assert.True(Compare(Snap("postgresql", risky), Snap("postgresql", current)).Differences.Single().Destructive);
        Assert.False(Compare(Snap("postgresql", safe), Snap("postgresql", current)).Differences.Single().Destructive);
    }

    [Theory]
    [InlineData("int(11)", "int")]
    [InlineData("bigint(20) unsigned", "bigint unsigned")]
    [InlineData("VARCHAR(80)", "varchar(80)")]
    [InlineData("character  varying(80)", "character varying(80)")]
    public void TheSameDialectComparesTheNativeTypeWithoutDisplayWidthsAndCase(string a, string b)
    {
        var comparison = Compare(Snap("mysql", Table("t", [Col("c", a)])), Snap("mysql", Table("t", [Col("c", b)])));

        Assert.Empty(comparison.Differences);
    }

    [Fact]
    public void AcrossDialects_TypesAreComparedByTheirPortableForm()
    {
        var pg = Table("t", [Col("c", "character varying(80)", AdminColumnType.Text, length: 80), Col("n", "numeric(10,2)", AdminColumnType.Decimal, precision: 10, scale: 2)]);
        var ms = Table("t", [Col("c", "nvarchar(80)", AdminColumnType.Text, length: 80), Col("n", "decimal(10,2)", AdminColumnType.Decimal, precision: 10, scale: 2)]);

        Assert.Empty(Compare(Snap("postgresql", pg), Snap("sqlserver", ms)).Differences);
    }

    [Fact]
    public void AcrossDialects_ATypeWithoutAPortableForm_CannotBeVerified()
    {
        var pg = Table("t", [Col("c", "text[]", null)]);
        var ms = Table("t", [Col("c", "nvarchar(max)", AdminColumnType.Text)]);

        var comparison = Compare(Snap("postgresql", pg), Snap("sqlserver", ms));

        Assert.Equal(["column.type_not_verifiable"], Codes(comparison));
        Assert.Equal(SchemaDifferenceClass.NotVerifiable, comparison.Differences[0].Class);
        Assert.Empty(comparison.Plan.Changes);
    }

    [Theory]
    [InlineData("'Recife'::character varying", "(N'Recife')", true)]
    [InlineData("0", "((0))", true)]
    [InlineData("(0)", "0", true)]
    [InlineData("'A'", "'a'", false)]
    [InlineData("1", "2", false)]
    public void DefaultsWrittenInDifferentWaysAreTheSame(string a, string b, bool equal)
    {
        var desired = Table("t", [Col("c", "integer", defaultValue: a)]);
        var current = Table("t", [Col("c", "integer", defaultValue: b)]);

        var comparison = Compare(Snap("postgresql", desired), Snap("sqlserver", current));

        Assert.Equal(equal, comparison.Differences.Count == 0);
    }

    [Fact]
    public void AcrossDialects_AnExpressionDefaultCannotBeVerified()
    {
        var comparison = Compare(
            Snap("postgresql", Table("t", [Col("c", "timestamp", AdminColumnType.DateTime, defaultValue: "now()")])),
            Snap("sqlserver", Table("t", [Col("c", "datetime2(7)", AdminColumnType.DateTime, defaultValue: "getdate()")])));

        Assert.Equal(["column.default_not_verifiable"], Codes(comparison));
    }

    [Fact]
    public void ThePrimaryKeyIsDroppedAndAdded_WhenItsColumnsChange()
    {
        var desired = Table("t", [Col("a", "integer", nullable: false), Col("b", "integer", nullable: false)], new SchemaKey("pk_new", ["a", "b"]));
        var current = Table("t", [Col("a", "integer", nullable: false), Col("b", "integer", nullable: false)], new SchemaKey("pk_old", ["a"]));

        var comparison = Compare(Snap("postgresql", desired), Snap("postgresql", current));

        Assert.Equal(["primary_key.drop", "primary_key.add"], Codes(comparison));
        Assert.Equal("pk_old", Change<DropPrimaryKeyChange>(comparison).Key.Name);
        Assert.Equal(["a", "b"], Change<AddPrimaryKeyChange>(comparison).Key.Columns);
    }

    [Fact]
    public void KeysAndIndexesAreComparedByStructure_NotByName()
    {
        var desired = Table("t", [Col("a", "integer"), Col("b", "integer")], uniques: [new SchemaKey("uq_x", ["a"])], indexes: [new SchemaIndex("ix_a", ["a"], false), new SchemaIndex("ix_new", ["b"], false)]);
        var current = Table("t", [Col("a", "integer"), Col("b", "integer")], uniques: [new SchemaKey("t_a_key", ["a"])], indexes: [new SchemaIndex("idx_a", ["a"], false), new SchemaIndex("ix_old", ["a", "b"], false)]);

        var comparison = Compare(Snap("postgresql", desired), Snap("postgresql", current));

        Assert.Equal(["index.drop", "index.add"], Codes(comparison));
        Assert.Equal("ix_old", Change<DropIndexChange>(comparison).Index.Name);
        Assert.Equal("ix_new", Change<CreateIndexChange>(comparison).Index.Name);
    }

    [Fact]
    public void AUniqueIndexAndAPlainIndexOnTheSameColumnsDiffer()
    {
        var desired = Table("t", [Col("a", "integer")], indexes: [new SchemaIndex("ix", ["a"], true)]);
        var current = Table("t", [Col("a", "integer")], indexes: [new SchemaIndex("ix", ["a"], false)]);

        Assert.Equal(["index.drop", "index.add"], Codes(Compare(Snap("postgresql", desired), Snap("postgresql", current))));
    }

    [Fact]
    public void ForeignKeys_TreatRestrictAndNoActionAsTheSame_ButNotOtherActions()
    {
        SchemaTable With(string onDelete, string onUpdate) => Table("t", [Col("c", "integer")], foreignKeys: [new SchemaForeignKey("fk", ["c"], null, "other", ["id"], onDelete, onUpdate)]);

        Assert.Empty(Compare(Snap("mariadb", With("NO ACTION", "NO ACTION"), Table("other")), Snap("mariadb", With("RESTRICT", "RESTRICT"), Table("other"))).Differences);
        var different = Compare(Snap("mariadb", With("CASCADE", "NO ACTION"), Table("other")), Snap("mariadb", With("NO ACTION", "NO ACTION"), Table("other")));
        Assert.Equal(["foreign_key.drop", "foreign_key.add"], Codes(different));
        Assert.Equal(["DropForeignKeyChange", "AddForeignKeyChange"], different.Plan.Changes.Select(c => c.GetType().Name));
    }

    [Fact]
    public void Checks_AreComparedByNormalizedExpression_InTheSameDialect()
    {
        var desired = Table("t", [Col("c", "integer")], checks: [new SchemaCheck("ck", "((c >= (0)))")]);
        var same = Table("t", [Col("c", "integer")], checks: [new SchemaCheck("other_name", "(c>=0)")]);
        var other = Table("t", [Col("c", "integer")], checks: [new SchemaCheck("ck", "(c > 5)")]);

        Assert.Empty(Compare(Snap("postgresql", desired), Snap("postgresql", same)).Differences);
        Assert.Equal(["check.drop", "check.add"], Codes(Compare(Snap("postgresql", desired), Snap("postgresql", other))));
    }

    [Fact]
    public void Checks_AcrossDialects_CannotBeVerified()
    {
        var desired = Table("t", [Col("c", "integer")], checks: [new SchemaCheck("ck", "(c >= 0)")]);

        var comparison = Compare(Snap("postgresql", desired), Snap("sqlserver", Table("t", [Col("c", "integer")])));

        Assert.Equal(["check.not_verifiable"], Codes(comparison));
        Assert.Empty(comparison.Plan.Changes);
    }

    [Fact]
    public void WhatTheReaderLeftOut_IsReportedAsNotVerifiable_OnBothSides()
    {
        var desired = new SchemaSnapshot("postgresql", null, null, [Table("t")], [new("schema.index_expression", "An index on an expression was left out.", "t.ix")]);
        var current = new SchemaSnapshot("postgresql", null, null, [Table("t")], [new("schema.checks_not_read", "Check constraints of SQLite are not read.", null)]);

        var comparison = Compare(desired, current);

        Assert.All(comparison.Differences, d => Assert.Equal(SchemaDifferenceClass.NotVerifiable, d.Class));
        Assert.Equal(["(desired) An index on an expression was left out.", "(current) Check constraints of SQLite are not read."], comparison.Differences.Select(d => d.Description));
    }

    [Fact]
    public void AnIdentityDifference_IsNotVerifiable_AndChangesNothing()
    {
        var desired = Table("t", [Col("id", "integer", nullable: false, identity: true)]);
        var current = Table("t", [Col("id", "integer", nullable: false)]);

        var comparison = Compare(Snap("postgresql", desired), Snap("postgresql", current));

        Assert.Equal(["column.identity_not_verifiable"], Codes(comparison));
        Assert.Empty(comparison.Plan.Changes);
    }

    [Fact]
    public void NewTablesAreCreatedReferencedFirst_WithTheCycleDeferred_AndTheirForeignKeysLast()
    {
        var a = Table("a", foreignKeys: [new SchemaForeignKey("fk_a_b", ["id"], null, "b", ["id"], "NO ACTION", "NO ACTION")]);
        var b = Table("b", foreignKeys: [new SchemaForeignKey("fk_b_a", ["id"], null, "a", ["id"], "NO ACTION", "NO ACTION")]);

        var comparison = Compare(Snap("postgresql", a, b), Snap("postgresql"));

        Assert.Equal(["CreateTableChange", "CreateTableChange", "AddForeignKeyChange"], comparison.Plan.Changes.Select(c => c.GetType().Name));
        Assert.Equal("fk_a_b", Change<AddForeignKeyChange>(comparison).ForeignKey.Name);
    }

    [Fact]
    public void DroppedTablesGoReferencingFirst_AfterDroppingTheForeignKeysBetweenThem()
    {
        var parent = Table("parent");
        var child = Table("child", foreignKeys: [new SchemaForeignKey("fk_child", ["id"], null, "parent", ["id"], "NO ACTION", "NO ACTION")]);

        var comparison = Compare(Snap("postgresql"), Snap("postgresql", parent, child));

        Assert.Equal(["DropForeignKeyChange", "DropTableChange", "DropTableChange"], comparison.Plan.Changes.Select(c => c.GetType().Name));
        Assert.Equal(["child", "parent"], comparison.Plan.Changes.OfType<DropTableChange>().Select(c => c.Table.Name));
    }

    [Fact]
    public void ThePlanRunsInTheOrderOfThePhases()
    {
        var desired = Snap(
            "postgresql",
            Table("kept", [Col("id", "integer", nullable: false), Col("added", "integer"), Col("changed", "text", AdminColumnType.Text)], new SchemaKey("pk", ["id"]),
                indexes: [new SchemaIndex("ix_new", ["added"], false)], foreignKeys: [new SchemaForeignKey("fk_new", ["added"], null, "fresh", ["id"], "NO ACTION", "NO ACTION")]),
            Table("fresh"));
        var current = Snap(
            "postgresql",
            Table("kept", [Col("id", "integer", nullable: false), Col("gone", "integer"), Col("changed", "integer")], new SchemaKey("pk", ["id"]),
                indexes: [new SchemaIndex("ix_old", ["gone"], false)], foreignKeys: [new SchemaForeignKey("fk_old", ["gone"], null, "old", ["id"], "NO ACTION", "NO ACTION")]),
            Table("old"));

        var comparison = Compare(desired, current);

        Assert.Equal(
            [
                "DropForeignKeyChange", "DropIndexChange", "DropColumnChange", "AlterColumnChange", "DropTableChange",
                "CreateTableChange", "AddColumnChange", "CreateIndexChange", "AddForeignKeyChange",
            ],
            comparison.Plan.Changes.Select(c => c.GetType().Name));
    }
}
