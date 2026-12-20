using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Abstractions.Import;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>Registers the Import/Export Engine.</summary>
public static class ImportExportServiceCollectionExtensions
{
    /// <summary>Registers the export writers.</summary>
    public static IServiceCollection AddMdaImportExport(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IExportWriterFactory, ExportWriterFactory>();
        services.TryAddSingleton<IImportReaderFactory, ImportReaderFactory>();
        return services;
    }
}
