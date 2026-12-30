using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.TestSupport;

/// <summary>The steps of a user management test against a real server (ADR-MDA-104).</summary>
internal static class AccessScenario
{
    public const string Password = "Mda!access-Test-2026";

    public static async Task ApplyAsync(IDatabaseConnector connector, IDatabaseSession session, params AccessChange[] changes)
    {
        var provider = (IDirectAccessControlProvider)connector.AccessControl!;
        var plan = provider.BuildScript(changes, null);
        Assert.True(plan.IsSuccess, plan.Error?.Message);
        foreach (var step in plan.Value)
        {
            Assert.DoesNotContain(Password, step.Masked, StringComparison.Ordinal);
            var run = await provider.RunAsync(session, step, TestContext.Current.CancellationToken);
            Assert.True(run.IsSuccess, $"{step.Masked}: {run.Error?.Message}");
        }
    }

    /// <summary>Creating a user that exists must be refused, not replace it.</summary>
    public static async Task RefusesToCreateAgainAsync(IDatabaseConnector connector, IDatabaseSession session, AccessChange create)
    {
        var provider = (IDirectAccessControlProvider)connector.AccessControl!;
        var step = Assert.Single(provider.BuildScript([create], null).Value);
        var run = await provider.RunAsync(session, step, TestContext.Current.CancellationToken);
        Assert.True(run.IsFailure);
    }

    public static async Task<IReadOnlyList<Dictionary<string, object?>>> ReadAsync(
        IDatabaseConnector connector, IDatabaseSession session, DatabaseCommand command)
    {
        var read = await ((IDirectAccessControlProvider)connector.AccessControl!).ReadAsync(session, command, TestContext.Current.CancellationToken);
        Assert.True(read.IsSuccess, read.Error?.Message);
        return read.Value;
    }

    public static async Task<bool> HasPrincipalAsync(IDatabaseConnector connector, IDatabaseSession session, string name)
    {
        var rows = await ReadAsync(connector, session, connector.AccessControl!.BuildPrincipalsCommand());
        return rows.Any(r => Convert.ToString(r["name"], CultureInfo.InvariantCulture) == name);
    }

    /// <summary>Signs in with the new user.</summary>
    public static async Task SignInAsync(IDatabaseConnector connector, string endpoint, string? database, string user)
    {
        var opened = await connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(endpoint, database, user, new SecretLease(Password.ToCharArray()), false, false, TimeSpan.FromSeconds(15), new Dictionary<string, string>()),
            TestContext.Current.CancellationToken);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await opened.Value.DisposeAsync();
    }
}
