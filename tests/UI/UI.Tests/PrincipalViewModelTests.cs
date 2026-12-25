using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The tab of a user or role: the privilege tree and the offer to update the vault (ADR-MDA-069).</summary>
public sealed class PrincipalViewModelTests
{
    private static DatabaseObject Object(string id, DatabaseObjectKind kind) =>
        new(id, id[(id.LastIndexOf('/') + 1)..], kind, null, null, null, null, null, null, new Dictionary<string, string?>());

    private static async Task<(PrincipalViewModel Page, FakeBackend Backend)> OpenAsync(bool own = false, params PrivilegeDto[] granted)
    {
        var backend = new FakeBackend
        {
            Principal = new PrincipalDetailsDto(
                new PrincipalDto("maria", true, false, false, false, false, true, null, null, own, false), [], [], granted, false, DateTimeOffset.UtcNow),
        };
        backend.Connections.Add(ShellAndPagesTests.Dto("Banco") with { Authentication = "UsernamePassword", UserName = "maria" });
        backend.Metadata[string.Empty] = [Object("schema/public", DatabaseObjectKind.Schema)];
        backend.Metadata["schema/public"] =
            [Object("table/public/a", DatabaseObjectKind.Table), Object("table/public/b", DatabaseObjectKind.Table), Object("view/public/v", DatabaseObjectKind.View)];
        var (shell, connections, workspaces) = ShellAndPagesTests.Build(backend);
        shell.CurrentPage = connections;
        await shell.LastNavigation;
        await connections.Connections[0].OpenCommand.ExecuteAsync(null);
        var page = new PrincipalViewModel(new FakeRunner(backend), Assert.Single(workspaces.Workspaces), "maria");
        await page.LoadCommand.ExecuteAsync(null);
        return (page, backend);
    }

    private static PrivilegeDto Grant(string table, string grantee = "maria") =>
        new("table", "public", table, "SELECT", false, grantee, grantee == "maria");

    private static async Task<PrivilegeNodeViewModel> ExpandAsync(PrincipalViewModel page)
    {
        var schema = Assert.Single(page.PrivilegeTree);
        schema.IsExpanded = true;
        await schema.Loading;
        return schema;
    }

    [Fact]
    public async Task Tree_ShowsWhatIsGranted_AndQueuesOnlyTheDifference()
    {
        var (page, _) = await OpenAsync(granted: [Grant("a"), Grant("b", "leitores")]);
        Assert.True(page.ShowTree);
        Assert.Null(Assert.Single(page.PrivilegeTree).IsChecked);
        var schema = await ExpandAsync(page);

        Assert.Equal(["a", "b"], schema.Children.Select(c => c.Name));
        Assert.Equal([true, false], schema.Children.Select(c => c.IsChecked == true));
        Assert.Contains("leitores", schema.Children[1].Note, StringComparison.Ordinal);

        schema.Children[0].IsChecked = false;
        var revoke = Assert.Single(page.Pending).Change;
        Assert.Equal((AccessChangeKind.RevokePrivilege, "public", "a", "SELECT"), (revoke.Kind, revoke.Schema, revoke.Object, revoke.Privilege));

        schema.Children[0].IsChecked = true;
        Assert.Empty(page.Pending);
    }

    [Fact]
    public async Task Tree_TheBoxOfASchemaMarksEveryTable_AndDiscardingRestoresThem()
    {
        var (page, _) = await OpenAsync(granted: [Grant("a")]);
        var schema = Assert.Single(page.PrivilegeTree);

        schema.IsChecked = true;
        await schema.Loading;

        var grant = Assert.Single(page.Pending).Change;
        Assert.Equal((AccessChangeKind.GrantPrivilege, "b"), (grant.Kind, grant.Object));
        Assert.True(schema.IsChecked);

        page.DiscardCommand.Execute(null);

        Assert.Null(schema.IsChecked);
    }

    [Fact]
    public async Task Tree_TheBoxOfASchemaGrantsTheSchema_WhenTheTypeIsSchema()
    {
        var (page, _) = await OpenAsync();
        page.GrantType = "schema";

        var schema = Assert.Single(page.PrivilegeTree);
        schema.IsChecked = true;

        var grant = Assert.Single(page.Pending).Change;
        Assert.Equal(("schema", null, "public", "USAGE"), (grant.ObjectType, grant.Schema, grant.Object, grant.Privilege));
        page.GrantType = "database";
        Assert.False(page.ShowTree);
        Assert.Empty(page.PrivilegeTree);
    }

    [Fact]
    public async Task OwnPassword_IsOfferedToTheVault_AndSavedOnlyWithConsent()
    {
        var (page, backend) = await OpenAsync(own: true);
        await ChangePasswordAsync(page);
        Assert.True(page.HasVaultQuestion);
        Assert.Empty(backend.VaultUpdates);

        await page.UpdateVaultCommand.ExecuteAsync(null);

        Assert.Equal([("maria", "nova senha")], backend.VaultUpdates);
        Assert.False(page.HasVaultQuestion);
    }

    [Fact]
    public async Task OwnPassword_RefusedOffer_SavesNothing()
    {
        var (page, backend) = await OpenAsync(own: true);
        await ChangePasswordAsync(page);

        page.KeepVaultCommand.Execute(null);
        await page.UpdateVaultCommand.ExecuteAsync(null);

        Assert.Empty(backend.VaultUpdates);
    }

    [Fact]
    public async Task PasswordOfAnotherUser_IsNotOfferedToTheVault()
    {
        var (page, backend) = await OpenAsync(own: false);

        await ChangePasswordAsync(page);

        Assert.Single(backend.AppliedChanges);
        Assert.False(page.HasVaultQuestion);
    }

    private static async Task ChangePasswordAsync(PrincipalViewModel page)
    {
        page.Password = page.PasswordAgain = "nova senha";
        await page.SaveCommand.ExecuteAsync(null);
        await page.ApplyCommand.ExecuteAsync(null);
    }
}
