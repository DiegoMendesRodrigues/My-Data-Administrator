using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The commands of backup and restore per server (ADR-MDA-046).</summary>
public sealed class BackupProviderTests
{
    private readonly RelationalBackupProvider _sqlServer = new(BackupFlavor.SqlServer);

    [Fact]
    public void SqlServer_Backup_IsCopyOnly_WithChecksumAndAVerification_AndQuotesTheNames()
    {
        var script = _sqlServer.BuildBackup("my]db", "C:\\b\\o'brien.bak").Value;

        Assert.Equal("BACKUP DATABASE [my]]db] TO DISK = N'C:\\b\\o''brien.bak' WITH COPY_ONLY, INIT, CHECKSUM", script.Main.Text);
        Assert.StartsWith("RESTORE VERIFYONLY FROM DISK = N'C:\\b\\o''brien.bak'", script.Verify!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void SqlServer_Restore_TakesExclusiveAccess_AndAlwaysGoesBackToMultiUser()
    {
        var script = _sqlServer.BuildRestore("shop", "/b/x.bak").Value;

        Assert.Equal(["USE master", "ALTER DATABASE [shop] SET SINGLE_USER WITH ROLLBACK IMMEDIATE"], script.Before.Select(c => c.Text));
        Assert.StartsWith("RESTORE DATABASE [shop] FROM DISK = N'/b/x.bak' WITH REPLACE", script.Main.Text, StringComparison.Ordinal);
        Assert.Equal("ALTER DATABASE [shop] SET MULTI_USER", Assert.Single(script.After).Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a\nb")]
    public void PathsThatCannotBeTaken_AreRefused(string path)
    {
        Assert.Equal("backup.path_invalid", _sqlServer.BuildBackup("db", path).Error!.Code);
        Assert.Equal("backup.path_invalid", new RelationalBackupProvider(BackupFlavor.DuckDb).BuildRestore(null, path).Error!.Code);
    }

    [Fact]
    public void SqlServer_NeedsTheDatabaseName()
    {
        Assert.Equal("backup.database_unknown", _sqlServer.BuildBackup(null, "/b/x.bak").Error!.Code);
    }

    [Fact]
    public void Sqlite_BacksUpByVacuumInto_AndCannotRestoreFromASession()
    {
        var sqlite = new RelationalBackupProvider(BackupFlavor.Sqlite);

        Assert.Equal("VACUUM INTO '/b/x.db'", sqlite.BuildBackup(null, "/b/x.db").Value.Main.Text);
        Assert.True(sqlite.BuildRestore(null, "/b/x.db").IsFailure);
    }

    [Fact]
    public void DuckDb_ExportsAndImportsAFolder()
    {
        var duck = new RelationalBackupProvider(BackupFlavor.DuckDb);

        Assert.Equal("EXPORT DATABASE '/b/dir' (FORMAT PARQUET)", duck.BuildBackup(null, "/b/dir").Value.Main.Text);
        Assert.Equal("IMPORT DATABASE '/b/dir'", duck.BuildRestore(null, "/b/dir").Value.Main.Text);
    }
}
