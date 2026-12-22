using System.Data.Common;
using MyDataAdministrator.Connectors.Isolation;

if (args is not ["--pipe", { Length: > 0 } pipe])
{
    return 64;
}

return await HostServer.RunAsync(pipe, DriverCatalog.Resolve).ConfigureAwait(false);

/// <summary>The only drivers this helper may load. An id outside the list is refused: no arbitrary assembly is ever loaded.</summary>
internal static class DriverCatalog
{
    public static DbProviderFactory? Resolve(string providerId) => providerId switch
    {
        _ => null,
    };
}
