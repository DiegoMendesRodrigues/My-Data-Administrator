namespace MyDataAdministrator.TestSupport;

/// <summary>
/// Reads the admin connection string of a disposable test server. Without it the tests are skipped,
/// unless <c>MDA_REQUIRE_TEST_SERVERS=true</c> (the Linux CI job, where the servers run in containers):
/// there a missing server is a failure, so the phase exit condition is never met by skipped tests.
/// </summary>
internal static class TestServers
{
    public const string RequireVariable = "MDA_REQUIRE_TEST_SERVERS";

    /// <summary>
    /// Like <see cref="ConnectionString"/>, but a missing variable always skips: for servers too heavy for the regular CI job
    /// (Oracle), which run in their own workflow that sets the variable.
    /// </summary>
    public static string OptionalConnectionString(string variable, string purpose)
    {
        var connectionString = Environment.GetEnvironmentVariable(variable);
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        Assert.Skip($"{variable} is not set: no server for the {purpose}.");
        return string.Empty;
    }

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
