using System.Reflection;
using static MyDataAdministrator.Architecture.Tests.ProductionAssemblies;

namespace MyDataAdministrator.Architecture.Tests;

/// <summary>
/// Project-level dependency rules (DADS §4, EAS §6.2). Checked on compiled assembly references,
/// so a forbidden ProjectReference or PackageReference fails here even before any type uses it.
/// </summary>
public sealed class LayerDependencyTests
{
    private static readonly string[] ForbiddenEverywhereInCore =
    [
        "Avalonia", "Microsoft.EntityFrameworkCore", "Microsoft.Data.Sqlite", "System.Data.SQLite", "Npgsql",
        "Microsoft.Data.SqlClient", "MySqlConnector", "MySql.Data", "Oracle.ManagedDataAccess", "FirebirdSql", "Cassandra", "DuckDB", "Dapper", "Serilog",
    ];

    public static TheoryData<string, string[]> AllowedReferences => new()
    {
        { Name(PrimitivesAssembly), [] },
        { Name(IsolationAssembly), [] },
        { Name(DomainAssembly), [Name(PrimitivesAssembly)] },
        { Name(SecurityAbstractionsAssembly), [Name(PrimitivesAssembly), Name(DomainAssembly)] },
        { Name(ApplicationAbstractionsAssembly), [Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly)] },
        {
            Name(ApplicationAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Logging.Abstractions",
            ]
        },
        {
            Name(PersistenceAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(ApplicationAbstractionsAssembly), Name(SecurityAbstractionsAssembly),
                "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Abstractions", "Microsoft.EntityFrameworkCore.Relational",
                "Microsoft.EntityFrameworkCore.Sqlite",
                "Microsoft.Data.Sqlite",
                "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Logging.Abstractions",
            ]
        },
        { Name(LoggingAssembly), [Name(SecurityAbstractionsAssembly), "Serilog", "Serilog.Sinks.File"] },
        {
            Name(SecurityWindowsAssembly),
            [Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions"]
        },
        {
            Name(SecurityLinuxAssembly),
            [Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions"]
        },
        {
            Name(ExternalToolsAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(ApplicationAbstractionsAssembly), Name(ProcessesAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        { Name(ProcessesAssembly), [] },
        {
            Name(GitAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(ApplicationAbstractionsAssembly), Name(ProcessesAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(GitHostingAssembly),
            [Name(PrimitivesAssembly), Name(DomainAssembly), Name(ApplicationAbstractionsAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions"]
        },
        {
            Name(NetworkingAssembly),
            [Name(PrimitivesAssembly), Name(DomainAssembly), Name(ApplicationAbstractionsAssembly), Name(SecurityAbstractionsAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions", "Renci.SshNet"]
        },
        {
            Name(ProjectsAssembly),
            [Name(PrimitivesAssembly), Name(DomainAssembly), Name(ApplicationAbstractionsAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions"]
        },
        {
            Name(CloudAwsAssembly),
            [Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions", "AWSSDK.Core", "AWSSDK.RDS", "AWSSDK.DSQL"]
        },
        {
            Name(CloudAzureAssembly),
            [Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions", "Azure.Identity", "Azure.Core"]
        },
        {
            Name(CloudGoogleAssembly),
            [Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions", "Google.Apis.Auth", "Google.Apis", "Google.Apis.Core"]
        },
        {
            Name(ConnectivityAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Logging.Abstractions",
            ]
        },
        {
            Name(DataGenerationEngineAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions", "Bogus",
            ]
        },
        {
            Name(MigrationEngineAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(DataEngineAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(AiEngineAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(ModelingEngineAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(SecurityEngineAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(ImportExportEngineAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions", "SpreadCheetah", "Sylvan.Data.Excel",
            ]
        },
        {
            Name(SqlEngineAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(SqliteConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                Name(RelationalCommonAssembly), "Microsoft.Data.Sqlite", "SQLitePCLRaw.core", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(RelationalCommonAssembly),
            [Name(PrimitivesAssembly), Name(DomainAssembly), Name(ApplicationAbstractionsAssembly)]
        },
        {
            Name(ConnectorsCommonAssembly),
            [Name(PrimitivesAssembly), Name(DomainAssembly), Name(ApplicationAbstractionsAssembly), Name(SecurityAbstractionsAssembly)]
        },
        {
            Name(PostgreSqlConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                Name(RelationalCommonAssembly), "Npgsql", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(SqlServerConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                Name(RelationalCommonAssembly), "Microsoft.Data.SqlClient", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(MySqlConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                Name(RelationalCommonAssembly), "MySqlConnector", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(OracleConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                Name(RelationalCommonAssembly), "Oracle.ManagedDataAccess", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(FirebirdConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                Name(RelationalCommonAssembly), "FirebirdSql.Data.FirebirdClient", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(Db2ConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                Name(RelationalCommonAssembly), Name(IsolationAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            // The ODBC driver is loaded by the helper only: no reference to System.Data.Odbc here (ADR-MDA-090).
            Name(OdbcConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                Name(RelationalCommonAssembly), Name(IsolationAssembly), Name(ConnectorsCommonAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(DynamoDbConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly), Name(ConnectorsCommonAssembly),
                "AWSSDK.DynamoDBv2", "AWSSDK.Core", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(CosmosDbConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly), Name(ConnectorsCommonAssembly),
                "Microsoft.Azure.Cosmos.Client", "Azure.Core", "Newtonsoft.Json", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(CouchbaseConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly), Name(ConnectorsCommonAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(CouchDbConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly), Name(ConnectorsCommonAssembly), "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(CassandraConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly), Name(ConnectorsCommonAssembly), "CassandraCSharpDriver", "Cassandra", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(DuckDbConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly),
                Name(RelationalCommonAssembly), "DuckDB.NET.Data", "DuckDB.NET.Bindings", "Npgsql", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(MongoDbConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly), Name(ConnectorsCommonAssembly),
                "MongoDB.Driver", "MongoDB.Bson", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        {
            Name(RedisConnectorAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(SecurityAbstractionsAssembly), Name(ApplicationAbstractionsAssembly), Name(ConnectorsCommonAssembly),
                "StackExchange.Redis", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
        { Name(ResourcesAssembly), [] },
        {
            Name(ViewModelsAssembly),
            [
                Name(PrimitivesAssembly), Name(DomainAssembly), Name(ApplicationAbstractionsAssembly), Name(ResourcesAssembly),
                "CommunityToolkit.Mvvm", "Microsoft.Extensions.DependencyInjection.Abstractions",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(AllowedReferences))]
    public void Assembly_ReferencesOnlyAllowedAssemblies(string assemblyName, string[] allowed)
    {
        var assembly = All.Single(a => Name(a) == assemblyName);

        var unexpected = NonFrameworkReferences(assembly).Except(allowed, StringComparer.Ordinal).ToArray();

        Assert.True(unexpected.Length == 0, $"{assemblyName} must not reference: {string.Join(", ", unexpected)}");
    }

    [Fact]
    public void CoreAssemblies_DoNotReferenceUiPersistenceOrDrivers()
    {
        var violations = Core
            .SelectMany(a => a.GetReferencedAssemblies().Select(r => (From: Name(a), To: r.Name!)))
            .Where(x => ForbiddenEverywhereInCore.Any(f => x.To.StartsWith(f, StringComparison.OrdinalIgnoreCase)))
            .Select(x => $"{x.From} -> {x.To}")
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void ProductionAssemblies_FollowNamingConvention() =>
        Assert.All(All.Except([DesktopAssembly]), a => Assert.StartsWith(Root + ".", Name(a), StringComparison.Ordinal));

    [Fact]
    public void ViewModels_DoNotReferenceAvaloniaOrInfrastructure()
    {
        var references = ViewModelsAssembly.GetReferencedAssemblies().Select(r => r.Name!).ToArray();

        Assert.DoesNotContain(references, r => r.StartsWith("Avalonia", StringComparison.Ordinal));
        Assert.DoesNotContain(references, r => r.StartsWith(Root + ".Infrastructure", StringComparison.Ordinal));
        Assert.DoesNotContain(Name(ApplicationAssembly), references);
    }

    [Fact]
    public void OnlyControlsAndDesktopReferenceTheEditorComponent()
    {
        // ADR-MDA-001: the editor component (AvaloniaEdit, TextMate) is confined to Presentation.Controls,
        // so a contingency swap touches only that project; view models and engines never see it.
        var offenders = All
            .Where(a => a != ControlsAssembly && a != DesktopAssembly)
            .SelectMany(a => a.GetReferencedAssemblies().Select(r => (From: Name(a), To: r.Name!)))
            .Where(x => x.To.StartsWith("AvaloniaEdit", StringComparison.Ordinal) || x.To.StartsWith("TextMateSharp", StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void OnlyControlsAndDesktopReferenceTheDataGridComponent()
    {
        // ADR-MDA-017: the grid component is confined to Presentation.Controls (the Desktop only loads its theme).
        var offenders = All
            .Where(a => a != ControlsAssembly && a != DesktopAssembly)
            .SelectMany(a => a.GetReferencedAssemblies().Select(r => (From: Name(a), To: r.Name!)))
            .Where(x => x.To.StartsWith("Avalonia.Controls.DataGrid", StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void OnlyTheImportExportEngineReferencesTheSpreadsheetLibraries()
    {
        // ADR-MDA-019: SpreadCheetah (write) and Sylvan.Data.Excel (read) stay inside Engines/ImportExport.
        var offenders = All
            .Where(a => a != ImportExportEngineAssembly)
            .SelectMany(a => a.GetReferencedAssemblies().Select(r => (From: Name(a), To: r.Name!)))
            .Where(x => x.To.StartsWith("Sylvan", StringComparison.Ordinal) || x.To.StartsWith("SpreadCheetah", StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void OnlyTheDataGenerationEngineReferencesBogus()
    {
        // ADR-MDA-077: Bogus stays inside Engines/DataGeneration.
        var offenders = All
            .Where(a => a != DataGenerationEngineAssembly)
            .Where(a => a.GetReferencedAssemblies().Any(r => r.Name == "Bogus"))
            .Select(Name)
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void ViewModels_DoNotReferenceTheEditorComponent()
    {
        var references = ViewModelsAssembly.GetReferencedAssemblies().Select(r => r.Name!).ToArray();

        Assert.DoesNotContain(references, r => r.StartsWith("TextMateSharp", StringComparison.Ordinal) || r.StartsWith("Onigwrap", StringComparison.Ordinal));
    }

    [Fact]
    public void Controls_DependOnViewModelsButNotOnApplicationOrInfrastructure()
    {
        var references = ControlsAssembly.GetReferencedAssemblies().Select(r => r.Name!).ToArray();

        Assert.Contains(Name(ViewModelsAssembly), references);
        Assert.DoesNotContain(Name(ApplicationAssembly), references);
        Assert.DoesNotContain(references, r => r.StartsWith(Root + ".Infrastructure", StringComparison.Ordinal));
    }

    [Fact]
    public void OnlyDesktopReferencesTheApplicationImplementationAndInfrastructure()
    {
        var offenders = All
            .Where(a => a != DesktopAssembly)
            .SelectMany(a => a.GetReferencedAssemblies().Select(r => (From: Name(a), To: r.Name!)))
            .Where(x => x.To.StartsWith(Root + ".Infrastructure", StringComparison.Ordinal)
                && !x.From.StartsWith(Root + ".Infrastructure", StringComparison.Ordinal))
            .Select(x => $"{x.From} -> {x.To}")
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Connectors_DoNotReferenceEnginesOtherConnectorsOrInfrastructure()
    {
        var offenders = ConnectorAssemblies
            .SelectMany(c => c.GetReferencedAssemblies().Select(r => (From: Name(c), To: r.Name!)))
            .Where(x => x.To != x.From && !IsConnectorLibrary(x.To) && (x.To.StartsWith(Root + ".Connectors", StringComparison.Ordinal)
                || x.To.StartsWith(Root + ".Engines", StringComparison.Ordinal)
                || x.To.StartsWith(Root + ".Infrastructure", StringComparison.Ordinal)
                || x.To == Name(ApplicationAssembly)))
            .Select(x => $"{x.From} -> {x.To}")
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void OnlyDesktopReferencesConnectorsAndEngines()
    {
        var offenders = All
            .Where(a => a != DesktopAssembly)
            .SelectMany(a => a.GetReferencedAssemblies().Select(r => (From: Name(a), To: r.Name!)))
            .Where(x => !(IsConnectorLibrary(x.To) && ConnectorAssemblies.Any(c => Name(c) == x.From)))
            .Where(x => x.To.StartsWith(Root + ".Connectors", StringComparison.Ordinal)
                || x.To.StartsWith(Root + ".Engines", StringComparison.Ordinal))
            .Select(x => $"{x.From} -> {x.To}")
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void ConnectorLibraries_AreNotConnectors() =>
        Assert.All(
            ConnectorLibraries,
            library => Assert.DoesNotContain(
                library.GetTypes(),
                t => !t.IsAbstract && typeof(MyDataAdministrator.Application.Abstractions.Connectors.IDatabaseConnector).IsAssignableFrom(t)));

    [Fact]
    public void ProductionAssemblies_HaveNoReferenceCycles()
    {
        var graph = All.ToDictionary(
            Name,
            a => a.GetReferencedAssemblies().Select(r => r.Name!).Where(n => n.StartsWith(Root, StringComparison.Ordinal)).ToArray());

        foreach (var start in graph.Keys)
        {
            var stack = new Stack<string>(graph[start]);
            var seen = new HashSet<string>();
            while (stack.TryPop(out var next))
            {
                Assert.NotEqual(start, next);
                if (seen.Add(next) && graph.TryGetValue(next, out var deps))
                {
                    foreach (var dep in deps)
                    {
                        stack.Push(dep);
                    }
                }
            }
        }
    }

    private static IEnumerable<string> NonFrameworkReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(r => r.Name!)
            .Where(n => !IsFramework(n));

    private static bool IsFramework(string name) =>
        name is "netstandard" or "mscorlib"
        || name.StartsWith("System", StringComparison.Ordinal)
        || name.StartsWith("Microsoft.Win32", StringComparison.Ordinal);

    private static bool IsConnectorLibrary(string assemblyName) => ConnectorLibraries.Any(l => Name(l) == assemblyName);
}
