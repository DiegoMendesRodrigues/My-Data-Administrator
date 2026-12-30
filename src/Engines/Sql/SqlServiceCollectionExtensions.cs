using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>Registers the SQL engine.</summary>
public static class SqlServiceCollectionExtensions
{
    /// <summary>Registers the dialect registry, the statement splitter, the read-only classifier and the credential detector.</summary>
    public static IServiceCollection AddMdaSql(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<ISqlDialectRegistry, SqlDialectRegistry>();
        services.TryAddSingleton<IStatementSplitter, StatementSplitter>();
        services.TryAddSingleton<ISqlCompletionService, SqlCompletionService>();
        services.TryAddSingleton<IStatementClassifier, ConservativeStatementClassifier>();
        services.TryAddSingleton<ITransactionControlDetector, TransactionControlDetector>();
        services.TryAddSingleton<ISqlCredentialDetector, CredentialStatementDetector>();
        services.TryAddSingleton<IStatementRiskAnalyzer, StatementRiskAnalyzer>();
        services.TryAddSingleton<ISimpleSelectAnalyzer, SimpleSelectAnalyzer>();
        services.TryAddSingleton<ISqlLineBreaker, SqlLineBreaker>();
        services.TryAddSingleton<ISqlFormatter, SqlFormatter>();
        services.TryAddSingleton<ISqlParameterService, SqlParameterService>();
        services.TryAddSingleton<ISqlSnippetCatalog, SqlSnippetCatalog>();
        services.TryAddSingleton<ISqlLiteralMasker, SqlLiteralMasker>();
        services.TryAddSingleton<ISqlCheckTranslator, SqlCheckTranslator>();
        services.TryAddSingleton<IRoutineInstrumenter, RoutineInstrumenter>();
        return services;
    }
}
