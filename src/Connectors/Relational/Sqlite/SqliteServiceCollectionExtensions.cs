using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>Registration of the SQLite connector.</summary>
public static class SqliteServiceCollectionExtensions
{
    /// <summary>Registers <see cref="SqliteConnector"/> as an official connector (stateless singleton).</summary>
    public static IServiceCollection AddMdaSqliteConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, SqliteConnector>();
    }
}
