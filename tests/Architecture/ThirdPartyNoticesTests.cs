using System.Text.Json;
using System.Text.RegularExpressions;

namespace MyDataAdministrator.Architecture.Tests;

/// <summary>
/// RNF-MDA-014, ADR-MDA-002: every package the application ships, transitive ones included, is named in
/// <c>THIRD-PARTY-NOTICES.md</c>.
/// </summary>
public sealed class ThirdPartyNoticesTests
{
    [Theory]
    [InlineData("src/Desktop/Desktop")]
    [InlineData("src/Hosts/ConnectorHost")]
    public void Every_shipped_package_is_in_the_notices(string project)
    {
        var root = RepositoryRoot();
        var notices = File.ReadAllText(Path.Combine(root, "THIRD-PARTY-NOTICES.md"));
        using var lockFile = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, project, "packages.lock.json")));

        var missing = lockFile.RootElement.GetProperty("dependencies").EnumerateObject()
            .SelectMany(framework => framework.Value.EnumerateObject())
            .Where(package => package.Value.GetProperty("type").GetString() != "Project")
            .Select(package => package.Name)
            .Where(name => !IsNamed(notices, name))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(missing.Count == 0, "Missing in THIRD-PARTY-NOTICES.md: " + string.Join(", ", missing));
    }

    // The whole identifier: "Google.Apis" is not covered by "Google.Apis.Auth".
    private static bool IsNamed(string notices, string package) =>
        Regex.IsMatch(notices, $@"(?<![\w.]){Regex.Escape(package)}(?![\w]|\.\w)", RegexOptions.IgnoreCase);

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MyDataAdministrator.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (MyDataAdministrator.sln) not found.");
    }
}
