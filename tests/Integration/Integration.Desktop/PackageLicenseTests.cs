namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>RNF-MDA-014: the build puts beside the application the license texts that the packages bring.</summary>
public sealed class PackageLicenseTests
{
    [Theory]
    [InlineData("Oracle.ManagedDataAccess.Core")]
    [InlineData("Microsoft.Data.SqlClient.SNI.runtime")]
    [InlineData("FirebirdSql.Data.FirebirdClient")]
    [InlineData("System.Data.Odbc")] // Only the helper process ships it.
    public void ThePackagesLicenseFiles_AreShipped(string package)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "licenses", package);

        Assert.True(Directory.Exists(folder), $"There is no {folder}.");
        Assert.All(Directory.GetFiles(folder), file => Assert.NotEqual(0, new FileInfo(file).Length));
        Assert.NotEmpty(Directory.GetFiles(folder));
    }
}
