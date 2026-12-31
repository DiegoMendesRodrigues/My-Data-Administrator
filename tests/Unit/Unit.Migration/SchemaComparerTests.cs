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
    [InlineData("integer", AdminColumnType.Integer, null, "smallint", AdminColumnType.Integer, null, true)]
    [InlineData("smallint", AdminColumnType.Integer, null, "integer", AdminColumnType.Integer, null, false)]
    [InlineData("int", AdminColumnType.Integer, null, "int unsigned", AdminColumnType.BigInteger, null, true)]
    [InlineData("int unsigned", AdminColumnType.BigInteger, null, "bigint", AdminColumnType.BigInteger, null, false)]
    [InlineData("bigint unsigned", AdminColumnType.Decimal, null, "bigint", AdminColumnType.BigInteger, null, true)]
    [InlineData("double precision", AdminColumnType.Double, null, "real", AdminColumnType.Double, null, true)]
    [InlineData("real", AdminColumnType.Double, null, "double precision", AdminColumnType.Double, null, false)]
    [InlineData("timestamp(6) without time zone", AdminColumnType.DateTime, null, "timestamp(0) without time zone", AdminColumnType.DateTime, null, true)]
    [InlineData("datetime2(3)", AdminColumnType.DateTime, null, "datetime2(7)", AdminColumnType.DateTime, null, false)]
    [InlineData("datetime2(7)", AdminColumnType.DateTime, null, "smalldatetime", AdminColumnType.DateTime, null, true)]
    [InlineData("longtext", AdminColumnType.Text, null, "text", AdminColumnType.Text, null, true)]
    [InlineData("text", AdminColumnType.Text, null, "longtext", AdminColumnType.Text, null, false)]
    [InlineData("longblob", AdminColumnType.Binary, null, "blob", AdminColumnType.Binary, null, true)]
    [InlineData("nvarchar(50)", AdminColumnType.Text, 50, "varchar(80)", AdminColumnType.Text, 80, true)]
    public void ATypeChangeIsDestructiveOnlyWhenItDoesNotWiden(string from, AdminColumnType fromType, int? fromLength, string to, AdminColumnType toType, int? toLength, bool destructive)
    {
        var current = Table("t", [Col("c", from, fromType, length: fromLength)]);
        var desired = Table("t", [Col("c", to, toType, length: toLength)]);

        var comparison = Compare(Snap("postgresql", desired), Snap("postgresql", current));

        var alter = Change<AlterColumnChange>(comparison);
        Assert.Equal(destructive, alter.Destructive);
        Assert.Equal(destructive, comparison.Differences.Single().Destructive);
    }

    [Theory]
    [InlineData("numeric", null, null, "numeric(10,2)", 10, 2, true)]
    [InlineData("numeric(10,2)", 10, 2, "numeric", null, null, false)]
    [InlineData("numeric(10,2)", 10, 2, "numeric(12,2)", 12, 2, false)]
    [InlineData("numeric(10,2)", 10, 2, "numeric(10,4)", 10, 4, true)]
    [InlineData("numeric(10,2)", 10, 2, "numeric(10,1)", 10, 1, true)]
    [InlineData("integer", null, null, "numeric(5,2)", 5, 2, true)]
    [InlineData("integer", null, null, "numeric(12,2)", 12, 2, false)]
    [InlineData("bigint", null, null, "numeric(18,0)", 18, 0, true)]
    [InlineData("bigint", null, null, "numeric(19,0)", 19, 0, false)]
    public void ANumberKeepsItsDigits_OrTheChangeIsDestructive(string from, int? fromPrecision, int? fromScale, string to, int? precision, int? scale, bool destructive)
    {
        static AdminColumnType Of(string type) => type switch
        {
            "integer" => AdminColumnType.Integer,
            "bigint" => AdminColumnType.BigInteger,
            _ => AdminColumnType.Decimal,
        };

        var comparison = Compare(
            Snap("postgresql", Table("t", [Col("c", to, AdminColumnType.Decimal, precision: precision, scale: scale)])),
            Snap("postgresql", Table("t", [Col("c", from, Of(from), precision: fromPrecision, scale: fromScale)])));

        Assert.Equal(destructive, Change<AlterColumnChange>(comparison).Destructive);
    }

    // "public", "dbo" and "main" are the default schema of one database each; in the others they are schemas like any other.
    [Theory]
    [InlineData("postgresql", "public", "main")]
    [InlineData("sqlserver", "dbo", "public")]
    public void AnotherSchemaWithTheNameOfADefaultOne_IsNotTheDefaultSchema(string dialect, string own, string other)
    {
        var comparison = Compare(Snap(dialect, Table("t", schema: own)), Snap(dialect, Table("t", schema: own), Table("t", schema: other)));

        Assert.Equal(["table.drop"], Codes(comparison));
        Assert.Equal(other, Change<DropTableChange>(comparison).Table.Schema);
    }

    // Without its parentheses the rule is another one, and nothing said so.
    [Fact]
    public void ChecksThatDifferOnlyByTheirParentheses_AreReported()
    {
        static SchemaSnapshot With(string expression) => Snap("postgresql", Table("t", [Col("a", "integer")], checks: [new SchemaCheck("ck", expression)]));

        var comparison = Compare(With("((a > 0 OR a < -5) AND a <> 3)"), With("(a > 0 OR (a < -5 AND a <> 3))"));

        Assert.Equal(["check.drop", "check.add"], Codes(comparison));
        Assert.Empty(Compare(With("(((a > (0)) OR (a < (-5))) AND (a <> (3)))"), With("(a > 0 OR a < -5) AND a <> 3")).Differences);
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

    [Theory]
    [InlineData("a - (b - c) > 0", "a - b - c > 0", false)]
    [InlineData("(a - b) - c > 0", "a - b - c > 0", true)]
    [InlineData("(a + b) * c > 0", "a + b * c > 0", false)]
    [InlineData("a + (b * c) > (0)", "((a + b * c) > 0)", true)]
    [InlineData("NOT (a = 1 OR b = 2)", "NOT a = 1 OR b = 2", false)]
    [InlineData("(NOT (a = 1))", "NOT a = 1", true)]
    [InlineData("length((name)) > 3", "length(name) > 3", true)]
    [InlineData("status IN ('A', 'B')", "status IN ('A','b')", false)]
    [InlineData("name <> 'A (b'", "(name <> 'A (b')", true)]
    [InlineData("name <> 'It''s'", "name <> 'it''s'", false)]
    [InlineData("[qty]>=(0) AND [qty]<=(10)", "(qty >= 0) AND (qty <= 10)", true)]
    [InlineData("(name IS NOT NULL) AND (name NOT LIKE 'x%')", "name IS NOT NULL AND name NOT LIKE 'x%'", true)]
    [InlineData("a > 0)", "(a > 0", false)]
    public void Checks_AreTheSameOnlyWhenTheRuleIs(string a, string b, bool same)
    {
        static SchemaSnapshot With(string expression) => Snap("sqlserver", Table("t", [Col("a", "int")], checks: [new SchemaCheck("ck", expression)]));

        Assert.Equal(same, Compare(With(a), With(b)).Differences.Count == 0);
    }

    // The model may come from a file somebody else wrote.
    [Fact]
    public void AnEndlessCheck_IsComparedWithoutExhaustingTheStack()
    {
        static SchemaSnapshot With(string expression) => Snap("sqlserver", Table("t", [Col("a", "int")], checks: [new SchemaCheck("ck", expression)]));
        var deep = new string('(', 100_000) + "a" + new string(')', 100_000);
        var wide = string.Join(" + ", Enumerable.Repeat("a", 20_000)) + " > 0";

        Assert.Empty(Compare(With(deep), With(deep)).Differences);
        Assert.Empty(Compare(With(wide), With("(" + wide + ")")).Differences);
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
