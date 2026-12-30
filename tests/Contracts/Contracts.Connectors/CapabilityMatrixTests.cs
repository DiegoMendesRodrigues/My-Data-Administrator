using System.Reflection;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Cassandra;
using MyDataAdministrator.Connectors.CosmosDb;
using MyDataAdministrator.Connectors.Couchbase;
using MyDataAdministrator.Connectors.CouchDb;
using MyDataAdministrator.Connectors.Db2;
using MyDataAdministrator.Connectors.DuckDb;
using MyDataAdministrator.Connectors.DynamoDb;
using MyDataAdministrator.Connectors.Firebird;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Connectors.Odbc;
using MyDataAdministrator.Connectors.Oracle;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.Connectors.Redis;
using MyDataAdministrator.Connectors.Sqlite;
using MyDataAdministrator.Connectors.SqlServer;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.ContractTests.Connectors;

/// <summary>
/// Phase 2 exit (EFT §25, RF-MDA-015): every official connector declares every capability, explains
/// what is not complete, and <c>docs/connectors/README.md</c> shows exactly what the code declares.
/// Set <c>MDA_UPDATE_DOCS=true</c> to rewrite the matrix in the document from the manifests.
/// </summary>
public sealed class CapabilityMatrixTests
{
    private const string Start = "<!-- capability-matrix:start -->";
    private const string End = "<!-- capability-matrix:end -->";

    internal static readonly IReadOnlyList<IDatabaseConnector> Connectors =
    [
        new SqliteConnector(TimeProvider.System),
        new PostgreSqlConnector(TimeProvider.System),
        new SqlServerConnector(TimeProvider.System),
        new MySqlServerConnector(TimeProvider.System),
        new MariaDbConnector(TimeProvider.System),
        new DuckDbConnector(TimeProvider.System),
        new MongoDbConnector(TimeProvider.System),
        new RedisConnector(TimeProvider.System),
        new ValkeyConnector(TimeProvider.System),
        new AuroraPostgreSqlConnector(TimeProvider.System),
        new AlloyDbConnector(TimeProvider.System),
        new AuroraDsqlConnector(TimeProvider.System),
        new CloudSqlPostgreSqlConnector(TimeProvider.System),
        new AuroraMySqlConnector(TimeProvider.System),
        new CloudSqlMySqlConnector(TimeProvider.System),
        new SingleStoreConnector(TimeProvider.System),
        new AzureSqlConnector(TimeProvider.System),
        new AzureSqlManagedInstanceConnector(TimeProvider.System),
        new CloudSqlSqlServerConnector(TimeProvider.System),
        new FerretDbConnector(TimeProvider.System),
        new OracleConnector(TimeProvider.System),
        new FirebirdConnector(TimeProvider.System),
        new Db2Connector(TimeProvider.System),
        new OdbcConnector(TimeProvider.System),
        new CouchDbConnector(TimeProvider.System),
        new CouchbaseConnector(TimeProvider.System),
        new CosmosDbConnector(TimeProvider.System),
        new DynamoDbConnector(TimeProvider.System),
        new CassandraConnector(TimeProvider.System),
    ];

    private static readonly IReadOnlyList<string> AllKeys = typeof(CapabilityKeys)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!)
        .ToArray();

    private static CapabilityManifest Manifest(IDatabaseConnector connector, bool readOnly) =>
        connector.CapabilityProvider.GetManifest(new ConnectionContext(
            ConnectionId.New(), new ConnectorId(connector.Descriptor.Id), EnvironmentKind.Development, readOnly, null));

    public static TheoryData<string> ConnectorIds() => new(Connectors.Select(c => c.Descriptor.Id));

    [Theory]
    [MemberData(nameof(ConnectorIds))]
    public void Connector_DeclaresSchemasAndFolders(string id)
    {
        var connector = Connectors.Single(c => c.Descriptor.Id == id);
        string[] withSchemas =
        [
            "postgresql", "aurora-postgresql", "aurora-dsql", "alloydb", "cloudsql-postgresql",
            "sqlserver", "azure-sql", "azure-sql-mi", "cloudsql-sqlserver", "oracle", "db2", "duckdb", "odbc",
        ];

        Assert.Equal(withSchemas.Contains(id), connector.Descriptor.HasSchemas);
        Assert.Equal(connector.Descriptor.Family == "Relational" || id == "cassandra", connector.SchemaFolders.Contains(SchemaFolder.Tables));
        // The generic connector reads no indexes: the driver does not report them in a common way (ADR-MDA-090).
        Assert.Equal(connector.SchemaFolders.Contains(SchemaFolder.Tables) && id != "odbc", connector.SchemaFolders.Contains(SchemaFolder.Indexes));
        Assert.Equal(id == "cassandra" || id is "oracle" or "db2" || (withSchemas.Contains(id) && id is not ("aurora-dsql" or "duckdb" or "odbc") && !id.Contains("sql-mi") && !id.Contains("sqlserver") && id != "azure-sql"),
            connector.SchemaFolders.Contains(SchemaFolder.MaterializedViews));

        // Foreign tables, data types and aggregates, per the matrix of ADR-MDA-070.
        string[] postgres = ["postgresql", "aurora-postgresql", "alloydb", "cloudsql-postgresql"];
        string[] sqlServer = ["sqlserver", "azure-sql", "azure-sql-mi", "cloudsql-sqlserver"];
        string[] foreign = [.. postgres, .. sqlServer, "oracle", "db2", "firebird"];
        Assert.Equal(foreign.Contains(id), connector.SchemaFolders.Contains(SchemaFolder.ForeignTables));
        Assert.Equal(foreign.Contains(id) || id is "duckdb" or "cassandra", connector.SchemaFolders.Contains(SchemaFolder.DataTypes));
        Assert.Equal(
            postgres.Contains(id) || (sqlServer.Contains(id) && id != "azure-sql") || id is "oracle" or "cassandra",
            connector.SchemaFolders.Contains(SchemaFolder.Aggregates));
        Assert.Equal(id is "oracle" or "firebird" or "db2", connector.SchemaFolders.Contains(SchemaFolder.Packages));
        Assert.Equal(id is "oracle" or "db2" || sqlServer.Contains(id), connector.SchemaFolders.Contains(SchemaFolder.Synonyms));
        Assert.Equal(
            connector.Descriptor.Family == "Relational" && id is not ("duckdb" or "aurora-dsql" or "singlestore" or "odbc"),
            connector.SchemaFolders.Contains(SchemaFolder.Triggers));
    }

    [Theory]
    [MemberData(nameof(ConnectorIds))]
    public void Connector_DeclaresEveryCapabilityOnceAndExplainsWhatIsNotComplete(string id)
    {
        var connector = Connectors.Single(c => c.Descriptor.Id == id);
        foreach (var readOnly in new[] { false, true })
        {
            var manifest = Manifest(connector, readOnly);

            Assert.Equal(id, manifest.ConnectorId);
            Assert.Equal(connector.Descriptor.Version, manifest.ConnectorVersion);
            Assert.Equal(AllKeys.Order(StringComparer.Ordinal), manifest.Capabilities.Select(c => c.Key).Order(StringComparer.Ordinal));
            Assert.All(
                manifest.Capabilities.Where(c => c.State != CapabilityState.Complete),
                c => Assert.False(string.IsNullOrWhiteSpace(c.Explanation), $"{id} {c.Key} is {c.State} without an explanation."));
        }

        // A read-only profile never executes with the complete (writable) capability (RF-MDA-004).
        Assert.Equal(CapabilityState.ReadOnly, Manifest(connector, readOnly: true).GetState(CapabilityKeys.QueryExecute));
    }

    [Fact]
    public void Registry_HasNoDuplicateIds() =>
        Assert.Equal(Connectors.Count, Connectors.Select(c => c.Descriptor.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());

    [Fact]
    public void Documentation_ShowsTheDeclaredMatrix()
    {
        var path = Path.Combine(RepositoryRoot(), "docs", "connectors", "README.md");
        var document = File.ReadAllText(path).ReplaceLineEndings("\n");
        var start = document.IndexOf(Start, StringComparison.Ordinal);
        var end = document.IndexOf(End, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, $"{path} has no {Start} ... {End} block.");

        var expected = BuildMatrix();
        var current = document[(start + Start.Length)..end];
        if (current == expected)
        {
            return;
        }

        if (string.Equals(Environment.GetEnvironmentVariable("MDA_UPDATE_DOCS"), "true", StringComparison.OrdinalIgnoreCase))
        {
            File.WriteAllText(path, document[..(start + Start.Length)] + expected + document[end..]);
            return;
        }

        Assert.Fail($"The capability matrix in {path} is out of date. Run the test with MDA_UPDATE_DOCS=true, or use:\n{expected}");
    }

    private static string BuildMatrix()
    {
        var text = new StringBuilder("\n");
        text.Append("| | ").AppendJoin(" | ", Connectors.Select(c => c.Descriptor.DisplayName)).Append(" |\n");
        text.Append("|---|").Append(string.Concat(Connectors.Select(_ => "---|"))).Append('\n');
        Row("Id", c => $"`{c.Descriptor.Id}`");
        Row("Versão do conector", c => c.Descriptor.Version);
        Row("Autenticação", c => string.Join(", ", c.Descriptor.SupportedAuthenticationKinds));
        Row("Plataformas", c => string.Join(", ", c.Descriptor.SupportedPlatforms));
        foreach (var key in AllKeys)
        {
            Row($"`{key}`", c => Label(Manifest(c, false).GetState(key)));
        }

        Row($"`{CapabilityKeys.QueryExecute}` (perfil somente leitura)", c => Label(Manifest(c, true).GetState(CapabilityKeys.QueryExecute)));

        text.Append("\nObservações declaradas pelos conectores (texto do manifesto):\n\n");
        foreach (var connector in Connectors)
        {
            foreach (var readOnly in new[] { false, true })
            {
                foreach (var capability in Manifest(connector, readOnly).Capabilities.Where(c => c.Explanation is not null))
                {
                    if (readOnly && capability.Key != CapabilityKeys.QueryExecute)
                    {
                        continue;
                    }

                    text.Append($"- **{connector.Descriptor.DisplayName}**, `{capability.Key}`{(readOnly ? " (somente leitura)" : string.Empty)}: {capability.Explanation}\n");
                }
            }
        }

        return text.ToString();

        void Row(string header, Func<IDatabaseConnector, string> cell) =>
            text.Append("| ").Append(header).Append(" | ").AppendJoin(" | ", Connectors.Select(cell)).Append(" |\n");
    }

    private static string Label(CapabilityState state) => state switch
    {
        CapabilityState.Complete => "Completa",
        CapabilityState.Partial => "Parcial",
        CapabilityState.ReadOnly => "Somente leitura",
        CapabilityState.Unsupported => "Não suportada",
        _ => state.ToString(),
    };

    private static string RepositoryRoot()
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
