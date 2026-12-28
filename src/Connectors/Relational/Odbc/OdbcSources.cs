using Microsoft.Win32;

namespace MyDataAdministrator.Connectors.Odbc;

/// <summary>
/// The data sources and drivers registered on this computer, written as the address of a profile (<c>DSN=name</c>,
/// <c>DRIVER=name</c>). Only names are read, never the attributes of a source, which may hold a password. The driver manager
/// is not loaded in the application.
/// </summary>
internal static class OdbcSources
{
    public static IReadOnlyList<string> List() =>
        OperatingSystem.IsWindows() ? FromRegistry() : FromFiles(UnixFiles());

    private static List<string> FromRegistry()
    {
        var found = new List<string>();
        if (!OperatingSystem.IsWindows())
        {
            return found;
        }

        foreach (var (hive, path) in new[] { (Registry.CurrentUser, @"SOFTWARE\ODBC\ODBC.INI\ODBC Data Sources"), (Registry.LocalMachine, @"SOFTWARE\ODBC\ODBC.INI\ODBC Data Sources") })
        {
            using var key = hive.OpenSubKey(path);
            found.AddRange((key?.GetValueNames() ?? []).Where(n => n.Length > 0).Select(n => "DSN=" + n));
        }

        using var drivers = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ODBC\ODBCINST.INI\ODBC Drivers");
        found.AddRange((drivers?.GetValueNames() ?? []).Where(n => n.Length > 0).Select(n => "DRIVER=" + n));
        return Sorted(found);
    }

    private static List<(string Kind, string Path)> UnixFiles()
    {
        var folder = Environment.GetEnvironmentVariable("ODBCSYSINI") is { Length: > 0 } system ? system : "/etc";
        var user = Environment.GetEnvironmentVariable("ODBCINI") is { Length: > 0 } ini
            ? ini
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".odbc.ini");
        return [("DSN", user), ("DSN", Path.Combine(folder, "odbc.ini")), ("DRIVER", Path.Combine(folder, "odbcinst.ini"))];
    }

    /// <summary>The sections of the given <c>.ini</c> files; a file that is missing or cannot be read adds nothing.</summary>
    internal static List<string> FromFiles(IEnumerable<(string Kind, string Path)> files)
    {
        var found = new List<string>();
        foreach (var (kind, path) in files)
        {
            try
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                foreach (var line in File.ReadLines(path))
                {
                    var text = line.Trim();
                    if (text.Length > 2 && text[0] == '[' && text[^1] == ']' && text is not "[ODBC Data Sources]" and not "[ODBC Drivers]" and not "[ODBC]")
                    {
                        found.Add(kind + "=" + text[1..^1].Trim());
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Without permission the list is only shorter: the address can still be typed.
            }
        }

        return Sorted(found);
    }

    private static List<string> Sorted(List<string> found) =>
        [.. found.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s.StartsWith("DRIVER=", StringComparison.Ordinal)).ThenBy(s => s, StringComparer.OrdinalIgnoreCase)];
}
