using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>Scripts of the administrative actions per dialect (ADR-MDA-020).</summary>
public sealed class RelationalAdminBuilderTests
{
    private static RelationalAdminBuilder For(AdminFlavor flavor) => new(flavor switch
    {
        AdminFlavor.Sqlite => BrowseDialect.Sqlite,
        AdminFlavor.PostgreSql => BrowseDialect.PostgreSql,
        AdminFlavor.DuckDb => BrowseDialect.DuckDb,
        AdminFlavor.SqlServer => BrowseDialect.SqlServer,
        _ => BrowseDialect.MySql,
    }, flavor);

    private static string TableId(params string[] parts) => RelationalObjectId.Create(DatabaseObjectKind.Table, parts).Value;

    private static string SchemaId(params string[] parts) => RelationalObjectId.Create(DatabaseObjectKind.Schema, parts).Value;

    private static AdminActionRequest Request(AdminActionKind kind, string target, string? name = null, IReadOnlyList<AdminColumnSpec>? columns = null, IReadOnlyList<string>? index = null, bool unique = false) =>
        new(Guid.Empty, kind, target, name, columns, index, unique);

    [Fact]
    public void Schemas_AreCreatedAndDroppedOnlyWhereTheyExist_AndNeverInCascade()
    {
        var builder = For(AdminFlavor.PostgreSql);
        Assert.Equal("CREATE SCHEMA \"a\"\"b\"", builder.Build(Request(AdminActionKind.CreateSchema, string.Empty, "a\"b")).Value.Text);
        var drop = builder.Build(Request(AdminActionKind.DropSchema, SchemaId("sales"))).Value;
        Assert.Equal("DROP SCHEMA \"sales\"", drop.Text);
        Assert.True(drop.Destructive);

        foreach (var flavor in new[] { AdminFlavor.Sqlite, AdminFlavor.MySql })
        {
            Assert.Equal("admin.schema_unsupported", For(flavor).Build(Request(AdminActionKind.CreateSchema, string.Empty, "x")).Error!.Code);
            Assert.Equal("admin.schema_unsupported", For(flavor).Build(Request(AdminActionKind.DropSchema, SchemaId("x"))).Error!.Code);
        }
    }

    [Fact]
    public void DropView_NamesTheKindOfView_AndRefusesATable()
    {
        var builder = For(AdminFlavor.PostgreSql);
        var view = RelationalObjectId.Create(DatabaseObjectKind.View, "s", "v").Value;
        var materialized = RelationalObjectId.Create(DatabaseObjectKind.MaterializedView, "s", "m").Value;

        Assert.Equal("DROP VIEW \"s\".\"v\"", builder.Build(Request(AdminActionKind.DropView, view)).Value.Text);
        Assert.Equal("DROP MATERIALIZED VIEW \"s\".\"m\"", builder.Build(Request(AdminActionKind.DropView, materialized)).Value.Text);
        Assert.Equal("admin.target_invalid", builder.Build(Request(AdminActionKind.DropView, TableId("s", "t"))).Error!.Code);
    }

    [Theory]
    [InlineData(AdminFlavor.Sqlite, "DROP TABLE \"main\".\"it\"\"ems\"")]
    [InlineData(AdminFlavor.PostgreSql, "DROP TABLE \"main\".\"it\"\"ems\"")]
    [InlineData(AdminFlavor.DuckDb, "DROP TABLE \"main\".\"it\"\"ems\"")]
    [InlineData(AdminFlavor.SqlServer, "DROP TABLE [main].[it\"ems]")]
    [InlineData(AdminFlavor.MySql, "DROP TABLE `main`.`it\"ems`")]
    public void DropTable_QuotesEveryIdentifier_AndIsDestructive(AdminFlavor flavor, string expected)
    {
        var result = For(flavor).Build(Request(AdminActionKind.DropTable, TableId("main", "it\"ems")));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(expected, result.Value.Text);
        Assert.True(result.Value.Destructive);
        Assert.Equal("main.it\"ems", result.Value.Target);
    }

    [Theory]
    [InlineData(AdminFlavor.Sqlite, "DELETE FROM \"main\".\"t\"")]
    [InlineData(AdminFlavor.PostgreSql, "TRUNCATE TABLE \"main\".\"t\"")]
    [InlineData(AdminFlavor.DuckDb, "TRUNCATE TABLE \"main\".\"t\"")]
    [InlineData(AdminFlavor.SqlServer, "TRUNCATE TABLE [main].[t]")]
    [InlineData(AdminFlavor.MySql, "TRUNCATE TABLE `main`.`t`")]
    public void TruncateTable_IsADeleteInSqlite_AndCarriesTheDialectNote(AdminFlavor flavor, string expected)
    {
        var result = For(flavor).Build(Request(AdminActionKind.TruncateTable, TableId("main", "t")));

        Assert.Equal(expected, result.Value.Text);
        Assert.True(result.Value.Destructive);
        Assert.Equal(flavor == AdminFlavor.Sqlite, result.Value.Notes.Contains(RelationalAdminBuilder.NoteSqliteTruncate));
        Assert.Equal(flavor == AdminFlavor.MySql, result.Value.Notes.Contains(RelationalAdminBuilder.NoteImplicitCommit));
    }

    [Theory]
    [InlineData(AdminFlavor.Sqlite, "ALTER TABLE \"main\".\"t\" RENAME TO \"new\"")]
    [InlineData(AdminFlavor.PostgreSql, "ALTER TABLE \"main\".\"t\" RENAME TO \"new\"")]
    [InlineData(AdminFlavor.DuckDb, "ALTER TABLE \"main\".\"t\" RENAME TO \"new\"")]
    [InlineData(AdminFlavor.SqlServer, "EXEC sp_rename N'[main].[t]', N'new'")]
    [InlineData(AdminFlavor.MySql, "RENAME TABLE `main`.`t` TO `main`.`new`")]
    public void RenameTable_FollowsTheDialect(AdminFlavor flavor, string expected)
    {
        var result = For(flavor).Build(Request(AdminActionKind.RenameTable, TableId("main", "t"), "new"));

        Assert.Equal(expected, result.Value.Text);
        Assert.False(result.Value.Destructive);
        Assert.Contains(RelationalAdminBuilder.NoteRenameDependents, result.Value.Notes);
    }

    [Fact]
    public void SqlServerRename_DoublesQuotesInsideTheStrings()
    {
        var result = For(AdminFlavor.SqlServer).Build(Request(AdminActionKind.RenameTable, TableId("dbo", "o'brien"), "it's"));

        Assert.Equal("EXEC sp_rename N'[dbo].[o''brien]', N'it''s'", result.Value.Text);
    }

    [Theory]
    [InlineData(AdminFlavor.Sqlite, "CREATE UNIQUE INDEX \"main\".\"ix\" ON \"t\" (\"a\", \"b\")")]
    [InlineData(AdminFlavor.PostgreSql, "CREATE UNIQUE INDEX \"ix\" ON \"main\".\"t\" (\"a\", \"b\")")]
    [InlineData(AdminFlavor.DuckDb, "CREATE UNIQUE INDEX \"ix\" ON \"main\".\"t\" (\"a\", \"b\")")]
    [InlineData(AdminFlavor.SqlServer, "CREATE UNIQUE INDEX [ix] ON [main].[t] ([a], [b])")]
    [InlineData(AdminFlavor.MySql, "CREATE UNIQUE INDEX `ix` ON `main`.`t` (`a`, `b`)")]
    public void CreateIndex_PutsTheSchemaWhereTheDialectWantsIt(AdminFlavor flavor, string expected)
    {
        var result = For(flavor).Build(Request(AdminActionKind.CreateIndex, TableId("main", "t"), "ix", index: ["a", "b"], unique: true));

        Assert.Equal(expected, result.Value.Text);
        Assert.False(result.Value.Destructive);
    }

    [Theory]
    [InlineData(AdminFlavor.Sqlite, "DROP INDEX \"main\".\"ix\"")]
    [InlineData(AdminFlavor.PostgreSql, "DROP INDEX \"main\".\"ix\"")]
    [InlineData(AdminFlavor.SqlServer, "DROP INDEX [ix] ON [main].[t]")]
    [InlineData(AdminFlavor.MySql, "DROP INDEX `ix` ON `main`.`t`")]
    public void DropIndex_FollowsTheDialect_AndIsDestructive(AdminFlavor flavor, string expected)
    {
        var result = For(flavor).Build(Request(AdminActionKind.DropIndex, TableId("main", "t"), "ix"));

        Assert.Equal(expected, result.Value.Text);
        Assert.True(result.Value.Destructive);
    }

    private static readonly AdminColumnSpec[] Columns =
    [
        new("id", AdminColumnType.Integer, PrimaryKey: true),
        new("name", AdminColumnType.Text, Length: 50, Nullable: false),
        new("price", AdminColumnType.Decimal, Precision: 10, Scale: 2),
        new("at", AdminColumnType.DateTimeOffset),
    ];

    [Theory]
    [InlineData(AdminFlavor.Sqlite, "CREATE TABLE \"main\".\"new\" (\"id\" INTEGER NOT NULL, \"name\" TEXT NOT NULL, \"price\" NUMERIC(10,2), \"at\" TEXT, PRIMARY KEY (\"id\"))")]
    [InlineData(AdminFlavor.PostgreSql, "CREATE TABLE \"main\".\"new\" (\"id\" integer NOT NULL, \"name\" varchar(50) NOT NULL, \"price\" DECIMAL(10,2), \"at\" timestamptz, PRIMARY KEY (\"id\"))")]
    [InlineData(AdminFlavor.DuckDb, "CREATE TABLE \"main\".\"new\" (\"id\" INTEGER NOT NULL, \"name\" VARCHAR(50) NOT NULL, \"price\" DECIMAL(10,2), \"at\" TIMESTAMPTZ, PRIMARY KEY (\"id\"))")]
    [InlineData(AdminFlavor.SqlServer, "CREATE TABLE [main].[new] ([id] int NOT NULL, [name] nvarchar(50) NOT NULL, [price] DECIMAL(10,2), [at] datetimeoffset, PRIMARY KEY ([id]))")]
    [InlineData(AdminFlavor.MySql, "CREATE TABLE `main`.`new` (`id` INT NOT NULL, `name` VARCHAR(50) NOT NULL, `price` DECIMAL(10,2), `at` DATETIME(6), PRIMARY KEY (`id`))")]
    public void CreateTable_MapsThePortableTypes(AdminFlavor flavor, string expected)
    {
        var result = For(flavor).Build(Request(AdminActionKind.CreateTable, SchemaId("main"), "new", Columns));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(expected, result.Value.Text);
        Assert.Equal(flavor == AdminFlavor.MySql, result.Value.Notes.Contains(RelationalAdminBuilder.NoteNoOffset));
    }

    [Fact]
    public void Names_AreValidatedNotTrimmed()
    {
        var builder = For(AdminFlavor.PostgreSql);
        var table = TableId("main", "t");

        foreach (var bad in new[] { string.Empty, " x", "x ", "a\nb", new string('x', 64) })
        {
            Assert.Equal("admin.name_invalid", builder.Build(Request(AdminActionKind.RenameTable, table, bad)).Error!.Code);
        }

        Assert.True(builder.Build(Request(AdminActionKind.RenameTable, table, new string('x', 63))).IsSuccess);
        Assert.Equal("admin.name_invalid", builder.Build(Request(AdminActionKind.DropIndex, table, null)).Error!.Code);
    }

    [Fact]
    public void BadInput_IsRefused()
    {
        var builder = For(AdminFlavor.Sqlite);

        Assert.Equal("admin.target_invalid", builder.Build(Request(AdminActionKind.DropTable, "garbage")).Error!.Code);
        Assert.Equal("admin.target_invalid", builder.Build(Request(AdminActionKind.DropTable, SchemaId("main"))).Error!.Code);
        Assert.Equal("admin.target_invalid", builder.Build(Request(AdminActionKind.CreateTable, TableId("main", "t"), "n", Columns)).Error!.Code);
        Assert.Equal("admin.columns_invalid", builder.Build(Request(AdminActionKind.CreateTable, SchemaId("main"), "n", [])).Error!.Code);
        Assert.Equal("admin.columns_invalid", builder.Build(Request(AdminActionKind.CreateTable, SchemaId("main"), "n", [new("a", AdminColumnType.Integer), new("A", AdminColumnType.Integer)])).Error!.Code);
        Assert.Equal("admin.type_invalid", builder.Build(Request(AdminActionKind.CreateTable, SchemaId("main"), "n", [new("a", AdminColumnType.Decimal, Precision: 5, Scale: 9)])).Error!.Code);
        Assert.Equal("admin.columns_invalid", builder.Build(Request(AdminActionKind.CreateIndex, TableId("main", "t"), "ix", index: [])).Error!.Code);
        Assert.Equal("admin.columns_invalid", builder.Build(Request(AdminActionKind.CreateIndex, TableId("main", "t"), "ix", index: ["a", "a"])).Error!.Code);
    }

    [Fact]
    public void PostgresNames_WithCapitals_CarryTheCaseNote()
    {
        var result = For(AdminFlavor.PostgreSql).Build(Request(AdminActionKind.CreateTable, SchemaId("public"), "Clientes", [new("id", AdminColumnType.Integer)]));

        Assert.Contains(RelationalAdminBuilder.NoteCaseSensitive, result.Value.Notes);
    }

    [Theory]
    [InlineData(AdminFlavor.PostgreSql, "VACUUM \"main\".\"t\"", "VACUUM")]
    [InlineData(AdminFlavor.DuckDb, "VACUUM ANALYZE \"main\".\"t\"", "VACUUM ANALYZE")]
    [InlineData(AdminFlavor.Sqlite, null, "VACUUM")]
    [InlineData(AdminFlavor.SqlServer, null, null)]
    [InlineData(AdminFlavor.MySql, null, null)]
    public void Vacuum_ExistsOnlyWhereTheDatabaseHasIt(AdminFlavor flavor, string? table, string? database)
    {
        var builder = For(flavor);

        var ofTable = builder.Build(Request(AdminActionKind.VacuumTable, TableId("main", "t")));
        var ofDatabase = builder.Build(Request(AdminActionKind.VacuumDatabase, string.Empty, "local"));

        Assert.Equal(table is not null, builder.SupportsVacuumTable);
        Assert.Equal(database is not null, builder.SupportsVacuumDatabase);
        Assert.Equal(table, ofTable.IsSuccess ? ofTable.Value.Text : null);
        Assert.Equal(database, ofDatabase.IsSuccess ? ofDatabase.Value.Text : null);
    }

    [Fact]
    public void Vacuum_CanBeTurnedOffForAServiceWithoutIt()
    {
        var builder = new RelationalAdminBuilder(BrowseDialect.PostgreSql, AdminFlavor.PostgreSql) { Vacuum = false };

        Assert.False(builder.SupportsVacuumTable);
        Assert.True(builder.Build(Request(AdminActionKind.VacuumDatabase, string.Empty)).IsFailure);
    }
}
