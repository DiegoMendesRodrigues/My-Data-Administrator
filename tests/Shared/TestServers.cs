namespace MyDataAdministrator.TestSupport;

/// <summary>
/// Reads the admin connection string of a disposable test server. Without it the tests are skipped,
/// unless <c>MDA_REQUIRE_TEST_SERVERS=true</c> (the Linux CI job, where the servers run in containers):
/// there a missing server is a failure, so the phase exit condition is never met by skipped tests.
/// </summary>
internal static class TestServers
{
    public const string RequireVariable = "MDA_REQUIRE_TEST_SERVERS";

    public static string ConnectionString(string variable, string purpose)
    {
        var connectionString = Environment.GetEnvironmentVariable(variable);
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var message = $"{variable} is not set: no server for the {purpose}.";
        if (string.Equals(Environment.GetEnvironmentVariable(RequireVariable), "true", StringComparison.OrdinalIgnoreCase))
        {
            Assert.Fail($"{message} {RequireVariable}=true requires it.");
        }

        Assert.Skip(message);
        return string.Empty;
    }
}
