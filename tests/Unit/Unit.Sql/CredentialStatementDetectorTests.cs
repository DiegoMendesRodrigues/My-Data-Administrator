using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

public sealed class CredentialStatementDetectorTests
{
    private static readonly CredentialStatementDetector Detector = new();

    [Theory]
    [InlineData("CREATE USER ana IDENTIFIED BY 'x'")]
    [InlineData("create login ana with password = 'x'")]
    [InlineData("ALTER ROLE admin WITH LOGIN PASSWORD 'x'")]
    [InlineData("alter user ana identified by 'x'")]
    [InlineData("SET PASSWORD FOR ana = 'x'")]
    [InlineData("CREATE OR REPLACE PERSISTENT SECRET s3 (TYPE S3, KEY_ID 'a', SECRET 'b')")]
    [InlineData("CREATE CREDENTIAL c WITH IDENTITY = 'a', SECRET = 'b'")]
    [InlineData("ATTACH 'host=db user=ana pAsSwOrD=x' AS pg (TYPE POSTGRES)")]
    [InlineData("select 1 -- password is hunter2")]
    [InlineData("select 'unterminated")]
    [InlineData("select 1; /* open comment")]
    [InlineData("select 1;\nCREATE ROLE reader")]
    public void MayContainCredentials_IsTrueWhenInDoubt(string sql) =>
        Assert.True(Detector.MayContainCredentials(sql));

    [Theory]
    [InlineData("select * from orders where id = 1")]
    [InlineData("insert into t (a) values ('x')")]
    [InlineData("create table users_old (id int)")]
    [InlineData("drop table t; select 2")]
    [InlineData("grant select on t to reader")]
    public void MayContainCredentials_IsFalseForOrdinaryCommands(string sql) =>
        Assert.False(Detector.MayContainCredentials(sql));
}
