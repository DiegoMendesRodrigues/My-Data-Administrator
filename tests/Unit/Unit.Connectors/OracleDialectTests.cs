using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The Oracle flavor of the shared builders (ADR-MDA-032): paging, literals, administrative scripts and DDL.</summary>
public sealed class OracleDialectTests
{
    private static readonly RelationalAdminBuilder Admin = new(BrowseDialect.Oracle, AdminFlavor.Oracle);

    private static string Table(params string[] parts) => RelationalObjectId.Create(DatabaseObjectKind.Table, parts).Value;

    private static DatabaseCommand Page(IReadOnlyList<BrowseColumn> columns, IReadOnlyList<object?>? after = null, int offset = 0, IReadOnlyList<BrowseFilter>? filters = null)
    {
        var result = new RelationalBrowseBuilder(BrowseDialect.Oracle).BuildPageCommand(
            new DataPageQuery(Table("HR", "EMP"), columns, [], filters ?? [], 50, after, offset));
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    [Fact]
    public void Browse_UsesOffsetFetch_AndColonParameters()
    {
        var id = new BrowseColumn("ID", true, BrowseValueKind.Integer);
        var name = new BrowseColumn("NAME", false, BrowseValueKind.Text);

        Assert.Equal("SELECT \"ID\", \"NAME\" FROM \"HR\".\"EMP\" ORDER BY \"ID\" OFFSET 0 ROWS FETCH NEXT 51 ROWS ONLY", Page([id, name]).Text);

        var next = Page([id, name], after: [7]);
        Assert.Contains("WHERE \"ID\" > :p0", next.Text, StringComparison.Ordinal);
        Assert.Equal(7, next.Parameters["p0"]);
    }

    [Fact]
    public void Browse_WithoutKeyOrSort_OrdersByTheFirstColumnPosition()
    {
        var name = new BrowseColumn("NAME", false, BrowseValueKind.Text);

        Assert.Contains("ORDER BY 1 OFFSET 0 ROWS", Page([name]).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Browse_TextFilter_CastsToVarchar2()
    {
        var name = new BrowseColumn("NAME", false, BrowseValueKind.Text);
        var command = Page([name], filters: [new BrowseFilter("NAME", BrowseOperator.Contains, "50%")]);

        Assert.Contains("CAST(\"NAME\" AS VARCHAR2(4000)) LIKE :p0 ESCAPE '!'", command.Text, StringComparison.Ordinal);
        Assert.Equal("%50!%%", command.Parameters["p0"]);
    }

    [Fact]
    public void Insert_CarriesOneRowAtATime() => Assert.Equal(1, new RelationalEditBuilder(BrowseDialect.Oracle).MaxRowsPerInsert(3));

    [Theory]
    [InlineData("it's", "'it''s'")]
    [InlineData(true, "1")]
    [InlineData(false, "0")]
    public void Literals_AreQuotedLikeOracle(object value, string expected) =>
        Assert.Equal(expected, new SqlLiteralFormatter(BrowseDialect.Oracle).FormatLiteral(value, out _));

    [Fact]
    public void DatesBytesAndOffsets_CarryTheirTypes()
    {
        var formatter = new SqlLiteralFormatter(BrowseDialect.Oracle);

        Assert.Equal("DATE '2026-12-21'", formatter.FormatLiteral(new DateOnly(2026, 12, 21), out _));
        Assert.Equal("TIMESTAMP '2026-12-21 10:30:00.5'", formatter.FormatLiteral(new DateTime(2026, 12, 21, 10, 30, 0, 500), out _));
        Assert.Equal("HEXTORAW('0A0B')", formatter.FormatLiteral(new byte[] { 10, 11 }, out _));
        Assert.StartsWith("TIMESTAMP '2026-12-21 10:30:00 -03:00", formatter.FormatLiteral(new DateTimeOffset(2026, 12, 21, 10, 30, 0, TimeSpan.FromHours(-3)), out _), StringComparison.Ordinal);
    }

    [Fact]
    public void Admin_DropTruncateAndRename_AreQualifiedAndCommitImplicitly()
    {
        var drop = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.DropTable, Table("HR", "EMP"), null, null, null, false));
        Assert.Equal("DROP TABLE \"HR\".\"EMP\"", drop.Value.Text);
        Assert.Contains(RelationalAdminBuilder.NoteImplicitCommit, drop.Value.Notes);

        var truncate = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.TruncateTable, Table("HR", "EMP"), null, null, null, false));
        Assert.Equal("TRUNCATE TABLE \"HR\".\"EMP\"", truncate.Value.Text);

        var rename = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.RenameTable, Table("HR", "EMP"), "STAFF", null, null, false));
        Assert.Equal("ALTER TABLE \"HR\".\"EMP\" RENAME TO \"STAFF\"", rename.Value.Text);
    }

    [Fact]
    public void Admin_CreateTable_UsesOracleTypes()
    {
        var schema = RelationalObjectId.Create(DatabaseObjectKind.Schema, "HR").Value;
        var columns = new[]
        {
            new AdminColumnSpec("ID", AdminColumnType.BigInteger, null, null, null, false, true),
            new AdminColumnSpec("NAME", AdminColumnType.Text, 80, null, null, false, false),
            new AdminColumnSpec("NOTE", AdminColumnType.Text, null, null, null, true, false),
            new AdminColumnSpec("PAID", AdminColumnType.Boolean, null, null, null, true, false),
            new AdminColumnSpec("AT", AdminColumnType.DateTimeOffset, null, null, null, true, false),
            new AdminColumnSpec("PRICE", AdminColumnType.Decimal, null, 10, 2, true, false),
        };

        var result = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.CreateTable, schema, "T", columns, null, false));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(
            "CREATE TABLE \"HR\".\"T\" (\"ID\" NUMBER(19) NOT NULL, \"NAME\" VARCHAR2(80 CHAR) NOT NULL, \"NOTE\" CLOB, \"PAID\" NUMBER(1), "
            + "\"AT\" TIMESTAMP(6) WITH TIME ZONE, \"PRICE\" NUMBER(10,2), PRIMARY KEY (\"ID\"))",
            result.Value.Text);
    }

    [Fact]
    public void Admin_CreateAndDropIndex_QualifyTheIndexName()
    {
        var create = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.CreateIndex, Table("HR", "EMP"), "IX_NAME", null, ["NAME"], true));
        Assert.Equal("CREATE UNIQUE INDEX \"HR\".\"IX_NAME\" ON \"HR\".\"EMP\" (\"NAME\")", create.Value.Text);

        var drop = Admin.Build(new AdminActionRequest(Guid.Empty, AdminActionKind.DropIndex, Table("HR", "EMP"), "IX_NAME", null, null, false));
        Assert.Equal("DROP INDEX \"HR\".\"IX_NAME\"", drop.Value.Text);
    }

    [Fact]
    public void SchemaDdl_PutsDefaultBeforeNotNull_AndUsesIdentity()
    {
        var table = new SchemaTable(
            "HR",
            "EMP",
            [
                new SchemaColumn("ID", "NUMBER(10)", AdminColumnType.Integer, null, 10, 0, false, null, true),
                new SchemaColumn("STATE", "VARCHAR2(5 CHAR)", AdminColumnType.Text, 5, null, null, false, "'NEW'", false),
            ],
            new SchemaKey("PK_EMP", ["ID"]),
            [],
            [],
            [],
            []);

        var result = Admin.BuildSchemaScript(new CreateTableChange(table), "oracle");

        Assert.True(result.IsSuccess, result.Error?.ToString());
        Assert.Equal(
            "CREATE TABLE \"HR\".\"EMP\" (\n"
            + "  \"ID\" NUMBER(10) GENERATED BY DEFAULT AS IDENTITY NOT NULL,\n"
            + "  \"STATE\" VARCHAR2(5 CHAR) DEFAULT 'NEW' NOT NULL,\n"
            + "  CONSTRAINT \"PK_EMP\" PRIMARY KEY (\"ID\")\n"
            + ")",
            result.Value.Statements[0].Text);
    }

    [Theory]
    [InlineData("VARCHAR2(50 CHAR)", AdminColumnType.Text, 50)]
    [InlineData("NUMBER(10,2)", AdminColumnType.Decimal, null)]
    [InlineData("TIMESTAMP(6) WITH TIME ZONE", AdminColumnType.DateTimeOffset, null)]
    [InlineData("TIMESTAMP(6)", AdminColumnType.DateTime, null)]
    [InlineData("RAW(16)", AdminColumnType.Binary, 16)]
    [InlineData("BINARY_DOUBLE", AdminColumnType.Double, null)]
    [InlineData("CLOB", AdminColumnType.Text, null)]
    public void SchemaTypes_MapsOracleNativeTypes(string native, AdminColumnType type, int? length)
    {
        var info = SchemaTypes.Map(native);

        Assert.Equal(type, info.Type);
        Assert.Equal(length, info.Length);
    }
}
