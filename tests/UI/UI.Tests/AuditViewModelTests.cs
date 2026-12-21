using MyDataAdministrator.Application.Contracts.Audit;
using MyDataAdministrator.Presentation.ViewModels.Audit;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The audit page: list, filter, settings and clear (RN-MDA-009).</summary>
public sealed class AuditViewModelTests
{
    [Fact]
    public async Task Page_ListsEvents_WithoutAnySqlText_AndSavesTheSettings()
    {
        var backend = new FakeBackend();
        backend.Connections.Add(ShellAndPagesTests.Dto("Vendas"));
        backend.AuditEvents.Add(new AuditEventDto(
            Guid.NewGuid(), backend.Connections[0].Id, "admin.table.drop", "main.t", "Blocked", DateTimeOffset.UtcNow, [new("env", "Production")]));
        var page = new AuditViewModel(new FakeRunner(backend));

        await page.OnNavigatedToAsync();

        var entry = Assert.Single(page.Entries);
        Assert.Equal("Vendas", entry.ConnectionName);
        Assert.Equal("admin.table.drop: main.t", entry.What);
        Assert.Contains("env=Production", entry.Details, StringComparison.Ordinal);
        Assert.True(entry.IsProblem);

        page.Enabled = false;
        page.RetentionDays = 3;
        await page.SaveSettingsCommand.ExecuteAsync(null);
        Assert.Equal(new AuditSettingsDto(false, 3, 1_500), backend.AuditSettings);

        page.AskClearCommand.Execute(null);
        Assert.True(page.IsConfirmingClear);
        await page.ConfirmClearCommand.ExecuteAsync(null);
        Assert.Empty(page.Entries);
        Assert.True(page.IsEmpty);
    }
}
