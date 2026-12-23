namespace MyDataAdministrator.Desktop;

/// <summary>
/// Where local data lives: <c>%LOCALAPPDATA%\MyDataAdministrator</c> on Windows and
/// <c>~/.local/share/MyDataAdministrator</c> on Linux. <c>MDA_DATA_DIR</c> overrides it
/// (portable use and tests); without it, the folder chosen in the preferences is used (<see cref="DataLocation"/>).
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

    /// <summary>Whether <see cref="OverrideVariable"/> sets the folder.</summary>
    public static bool IsOverridden => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(OverrideVariable));

    /// <summary>Resolves the paths: the environment variable, then the chosen folder, then the default one.</summary>
    public static AppPaths Resolve()
    {
        if (IsOverridden)
        {
            return new AppPaths(Path.GetFullPath(Environment.GetEnvironmentVariable(OverrideVariable)!));
        }

        return new AppPaths(DataLocation.Read(DefaultDirectory())?.Path ?? DefaultDirectory());
    }

    /// <summary>The folder used when nothing else was chosen.</summary>
    public static string DefaultDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
        "MyDataAdministrator");

    /// <summary>
    /// Creates the data folder for this user only. On Linux the usual umask leaves new files readable by every user of the machine, and the
    /// folder has the SQL history, the connection profiles, the backups and the logs; closing the folder closes all of them. A folder that
    /// already existed is closed too, unless it is one the user chose with <see cref="OverrideVariable"/>.
    /// </summary>
    public void EnsureDataDirectory()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(DataDirectory);
                return;
            }

            const UnixFileMode onlyUser = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            Directory.CreateDirectory(DataDirectory, onlyUser);
            if (DataDirectory == DefaultDirectory())
            {
                File.SetUnixFileMode(DataDirectory, onlyUser);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The local database reports the folder it cannot use when it starts.
        }
    }
}
