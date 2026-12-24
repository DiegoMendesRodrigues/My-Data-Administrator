using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The Queries page when the database user cannot read the server's statistics (RF-MDA-052).</summary>
public sealed class QueriesPermissionTests
{
    [Fact]
    public void ADeniedReadIsExplained_AndAnotherErrorKeepsTheServersText()
    {
        Assert.Equal(Strings.QueriesNoPermission, QueriesViewModel.Describe(new Error("mysql.1142", "SELECT command denied", ErrorCategory.Authorization)));
        Assert.Equal("boom", QueriesViewModel.Describe(new Error("mysql.1", "boom", ErrorCategory.Provider)));
    }
}
