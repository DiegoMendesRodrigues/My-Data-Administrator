namespace MyDataAdministrator.TestSupport;

/// <summary>The folder of the repository, for tests that read its files.</summary>
internal static class RepositoryFolder
{
    /// <summary>Finds the folder with the solution, above the one the tests run from.</summary>
    public static string Find()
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
