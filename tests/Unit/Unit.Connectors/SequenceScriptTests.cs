using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>Scripts that create and alter sequences (ADR-MDA-093).</summary>
public sealed class SequenceScriptTests
{
    private static RelationalAdminBuilder For(AdminFlavor flavor, string? dialect = null) => new(flavor switch
    {
        AdminFlavor.Sqlite => BrowseDialect.Sqlite,
        AdminFlavor.PostgreSql => BrowseDialect.PostgreSql,
        AdminFlavor.DuckDb => BrowseDialect.DuckDb,
        AdminFlavor.SqlServer => BrowseDialect.SqlServer,
        AdminFlavor.Oracle => BrowseDialect.Oracle,
        AdminFlavor.Firebird => BrowseDialect.Firebird,
        AdminFlavor.Db2 => BrowseDialect.Db2,
        _ => BrowseDialect.MySql,
    }, flavor, dialect);

    private static AdminActionRequest Create(SequenceSpec spec) =>
        new(Guid.Empty, AdminActionKind.CreateSequence, RelationalObjectId.Create(DatabaseObjectKind.Schema, "s").Value, "q") { Sequence = spec };

    private static AdminActionRequest Alter(SequenceSpec spec) =>
        new(Guid.Empty, AdminActionKind.AlterSequence, RelationalObjectId.Create(DatabaseObjectKind.Sequence, "s", "q").Value) { Sequence = spec };

    [Theory]
    [InlineData(AdminFlavor.PostgreSql, "CREATE SEQUENCE \"s\".\"q\" START WITH 5 INCREMENT BY 2 CACHE 1 NO CYCLE")]
    [InlineData(AdminFlavor.SqlServer, "CREATE SEQUENCE [s].[q] AS BIGINT START WITH 5 INCREMENT BY 2 NO CACHE NO CYCLE")]
    [InlineData(AdminFlavor.Oracle, "CREATE SEQUENCE \"s\".\"q\" START WITH 5 INCREMENT BY 2 NOCACHE NOCYCLE")]
    public void ANewSequence_UsesTheWordsOfTheDatabase(AdminFlavor flavor, string expected) =>
        Assert.Equal(expected, For(flavor).Build(Create(new SequenceSpec(Start: 5, Increment: 2, Cycle: false, Cache: 0))).Value.Text);

    [Fact]
    public void AnAlteration_WritesOnlyWhatWasGiven()
    {
        var script = For(AdminFlavor.PostgreSql).Build(Alter(new SequenceSpec(Restart: 100, Maximum: 500))).Value;

        Assert.Equal("ALTER SEQUENCE \"s\".\"q\" RESTART WITH 100 MAXVALUE 500", script.Text);
    }

    [Fact]
    public void WhatADatabaseCannotDo_IsRefused()
    {
        Assert.True(For(AdminFlavor.PostgreSql).Build(Alter(new SequenceSpec())).IsFailure);
        Assert.True(For(AdminFlavor.PostgreSql).Build(Create(new SequenceSpec(Increment: 0))).IsFailure);
        Assert.True(For(AdminFlavor.PostgreSql).Build(Create(new SequenceSpec(Start: 1.5m))).IsFailure);
        Assert.True(For(AdminFlavor.PostgreSql).Build(Create(new SequenceSpec(Minimum: 10, Maximum: 1))).IsFailure);
        Assert.True(For(AdminFlavor.Oracle).Build(Alter(new SequenceSpec(Restart: 1))).IsFailure);
        Assert.True(For(AdminFlavor.DuckDb).Build(Alter(new SequenceSpec(Increment: 2))).IsFailure);
        Assert.True(For(AdminFlavor.MySql).Build(Create(new SequenceSpec())).IsFailure);
        Assert.True(For(AdminFlavor.MySql, "mariadb").Build(Create(new SequenceSpec())).IsSuccess);
        Assert.True(For(AdminFlavor.Sqlite).Build(Create(new SequenceSpec())).IsFailure);
    }

    [Fact]
    public void Firebird_HasNoSchema()
    {
        var request = new AdminActionRequest(Guid.Empty, AdminActionKind.CreateSequence, string.Empty, "Q") { Sequence = new SequenceSpec(Start: 3) };

        Assert.Equal("CREATE SEQUENCE \"Q\" START WITH 3", For(AdminFlavor.Firebird).Build(request).Value.Text);
    }
}
