namespace MyDataAdministrator.Desktop;

/// <summary>
/// Where local data lives: <c>%LOCALAPPDATA%\MyDataAdministrator</c> on Windows and
/// <c>~/.local/share/MyDataAdministrator</c> on Linux. <c>MDA_DATA_DIR</c> overrides it
/// (portable use and tests).
/// </summary>
/// <param name="DataDirectory">Root folder of local data.</param>
internal sealed record AppPaths(string DataDirectory)
{
    /// <summary>Environment variable that overrides the data folder.</summary>
    public const string OverrideVariable = "MDA_DATA_DIR";

    /// <summary>Local SQLite database.</summary>
    public string DatabasePath => Path.Combine(DataDirectory, "mda.db");

    /// <summary>Folder of the log files.</summary>
    public string LogDirectory => Path.Combine(DataDirectory, "logs");

    /// <summary>Resolves the paths from the environment.</summary>
    public static AppPaths Resolve()
    {
        var overridden = Environment.GetEnvironmentVariable(OverrideVariable);
        var root = !string.IsNullOrWhiteSpace(overridden)
            ? Path.GetFullPath(overridden)
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
                "MyDataAdministrator");
        return new AppPaths(root);
    }
}
