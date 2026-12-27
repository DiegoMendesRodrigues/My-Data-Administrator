using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

/// <summary>What typed transaction control does to the session (ADR-MDA-089).</summary>
public sealed class TransactionControlDetectorTests
{
    private static readonly ITransactionControlDetector Detector =
        new ServiceCollection().AddMdaSql().BuildServiceProvider().GetRequiredService<ITransactionControlDetector>();

    [Theory]
    [InlineData("postgresql", "BEGIN", TransactionEffect.Begins)]
    [InlineData("postgresql", "-- x\n start transaction isolation level serializable", TransactionEffect.Begins)]
    [InlineData("postgresql", "COMMIT AND CHAIN", TransactionEffect.Begins)]
    [InlineData("postgresql", "COMMIT AND NO CHAIN", TransactionEffect.Ends)]
    [InlineData("postgresql", "END", TransactionEffect.Ends)]
    [InlineData("postgresql", "ROLLBACK TO SAVEPOINT a", TransactionEffect.None)]
    [InlineData("postgresql", "SAVEPOINT a", TransactionEffect.None)]
    [InlineData("postgresql", "SELECT 'BEGIN'", TransactionEffect.None)]
    [InlineData("postgresql", "-- BEGIN\nSELECT 1", TransactionEffect.None)]
    [InlineData("mysql", "BEGIN WORK", TransactionEffect.Begins)]
    [InlineData("mariadb", "BEGIN NOT ATOMIC SELECT 1; END", TransactionEffect.None)]
    [InlineData("mysql", "SET autocommit=0, sql_mode=''", TransactionEffect.ManualCommitOn)]
    [InlineData("mysql", "SET @@session.autocommit = OFF", TransactionEffect.ManualCommitOn)]
    [InlineData("mariadb", "SET autocommit := 1", TransactionEffect.ManualCommitOff)]
    [InlineData("mysql", "SET @a = 0", TransactionEffect.None)]
    [InlineData("mysql", "CREATE PROCEDURE p() BEGIN SELECT 1; END", TransactionEffect.None)]
    [InlineData("sqlserver", "BEGIN TRAN", TransactionEffect.Begins)]
    [InlineData("sqlserver", "BEGIN TRY SELECT 1 END TRY BEGIN CATCH SELECT 2 END CATCH", TransactionEffect.None)]
    [InlineData("sqlserver", "SET IMPLICIT_TRANSACTIONS ON", TransactionEffect.ManualCommitOn)]
    [InlineData("oracle", "BEGIN NULL; END;", TransactionEffect.None)]
    [InlineData("oracle", "SET TRANSACTION READ WRITE", TransactionEffect.Begins)]
    [InlineData("oracle", "ROLLBACK", TransactionEffect.Ends)]
    [InlineData("firebird", "COMMIT RETAIN", TransactionEffect.Begins)]
    [InlineData("sqlite", "BEGIN IMMEDIATE", TransactionEffect.Begins)]
    [InlineData("mongodb", "BEGIN", TransactionEffect.None)]
    public void Detect_ReadsTheControlOfEachDialect(string connector, string sql, TransactionEffect expected) =>
        Assert.Equal(expected, Detector.Detect(connector, sql));
}
