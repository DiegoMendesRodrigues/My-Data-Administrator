using System.Data.Common;
using System.Reflection;
using System.Runtime.Loader;
using MyDataAdministrator.Connectors.Isolation;

if (args is not ["--pipe", { Length: > 0 } pipe])
{
    return 64;
}

return await HostServer.RunAsync(pipe, DriverCatalog.Resolve).ConfigureAwait(false);

/// <summary>
/// The only drivers this helper may load (ADR-MDA-004, ADR-MDA-040). Each entry names one assembly and one factory type; the
/// assembly is read from the folder of the IBM client the user installed (<c>MDA_CLIENT_DIR</c>), never from anywhere else, and
/// is never redistributed with the application (ADR-MDA-002). An id outside the list is refused.
/// </summary>
internal static class DriverCatalog
{
    private static readonly Dictionary<string, (string Assembly, string Factory)> Drivers = new(StringComparer.Ordinal)
    {
        // IBM documents the Db2 provider as the way to reach Informix from .NET as well.
        ["db2"] = ("IBM.Data.Db2", "IBM.Data.Db2.DB2Factory"),
    };

    public static DbProviderFactory? Resolve(string providerId)
    {
        // ODBC ships with the helper; the drivers behind it are the ones the user installed (ADR-MDA-090).
        if (providerId == "odbc")
        {
            return System.Data.Odbc.OdbcFactory.Instance;
        }

        if (!Drivers.TryGetValue(providerId, out var driver))
        {
            return null;
        }

        var directory = Environment.GetEnvironmentVariable("MDA_CLIENT_DIR");
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
        {
            throw new DllNotFoundException("The folder of the database client was not given.");
        }

        var file = Path.Combine(directory, driver.Assembly + ".dll");
        if (!File.Exists(file))
        {
            throw new DllNotFoundException($"{driver.Assembly}.dll was not found in the client folder.");
        }

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
        var type = assembly.GetType(driver.Factory, throwOnError: false)
            ?? throw new BadImageFormatException($"{driver.Factory} was not found in {driver.Assembly}.");
        var instance = type.GetField("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as DbProviderFactory
            ?? throw new BadImageFormatException($"{driver.Factory} has no usable Instance.");
        return instance;
    }
}
