using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.Connectors.SqlServer;

namespace MyDataAdministrator.ContractTests.Connectors;

/// <summary>
/// One managed service per protocol runs the whole contract suite against the vanilla server of its family (ADR-MDA-030):
/// the services reuse the connector, so this proves the ID, the session and the manifest path of the subclasses.
/// </summary>
public sealed class AuroraPostgreSqlContractTests : PostgreSqlConnectorContractTests
{
    protected override PostgreSqlConnector Create() => new AuroraPostgreSqlConnector(TimeProvider.System);
}

/// <summary>See <see cref="AuroraPostgreSqlContractTests"/>.</summary>
public sealed class AzureSqlManagedInstanceContractTests : SqlServerConnectorContractTests
{
    protected override SqlServerConnector Create() => new AzureSqlManagedInstanceConnector(TimeProvider.System);
}

/// <summary>See <see cref="AuroraPostgreSqlContractTests"/>.</summary>
public sealed class AuroraMySqlContractTests : MySqlFamilyConnectorContractTests
{
    protected override string Variable => "MDA_TEST_MYSQL";

    protected override IDatabaseConnector Create() => new AuroraMySqlConnector(TimeProvider.System);
}
