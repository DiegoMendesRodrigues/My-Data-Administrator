using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.Engines.Migration;

namespace MyDataAdministrator.IntegrationTests.PostgreSql;

/// <summary>The plan of a batch transfer, its probes and its DDL (ADR-MDA-073) on a real PostgreSQL.</summary>
public sealed class PostgreSqlBatchTransferTests : IAsyncLifetime
{
    private readonly PostgreSqlServer _source = new();
    private readonly PostgreSqlServer _target = new();
    private readonly PostgreSqlConnector _connector = new(TimeProvider.System);
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _source.InitializeAsync();
        await _target.InitializeAsync();
        await _source.SeedAsync("""
            CREATE TABLE customers (id integer PRIMARY KEY, email text NOT NULL UNIQUE, age integer CONSTRAINT ck_age CHECK (age > 0));
            CREATE TABLE orders (id serial PRIMARY KEY, customer_id integer);
            CREATE INDEX ix_orders_customer ON orders (customer_id);
            INSERT INTO orders (customer_id) VALUES (99);
            ALTER TABLE orders ADD CONSTRAINT fk_orders_customer FOREIGN KEY (customer_id) REFERENCES customers (id) NOT VALID;
            """);
        _session = (await _connector.ConnectionFactory.OpenAsync(_source.Options(), Ct)).Value;
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _session.DisposeAsync();
        }

        await _target.DisposeAsync();
        await _source.DisposeAsync();
    }

    private async Task<long?> ProbeAsync(SchemaProbe probe, CancellationToken cancellationToken)
    {
        var command = _connector.AdminActions.BuildSchemaProbe(probe);
        Assert.True(command.IsSuccess, command.Error?.ToString());
        var run = await _connector.QueryExecutor.ExecuteAsync(_session!, command.Value with { TimeoutSeconds = 30 }, null, cancellationToken);
        Assert.True(run.IsSuccess, run.Error?.ToString());
        await foreach (var row in run.Value.ResultSets[0].Rows.WithCancellation(cancellationToken))
        {
            return Convert.ToInt64(row[0], CultureInfo.InvariantCulture);
        }

        return null;
    }

    [Fact]
    public async Task PlanProbesAndScript_RunOnTheServer_AndOrphansStayNotValidated()
    {
        var model = (await _connector.SchemaReader.ReadAsync(_session!, null, Ct)).Value;
        var empty = model with { Tables = [], Warnings = [] };
        var request = new BatchTransferRequest(Guid.NewGuid(), Guid.NewGuid(), [new BatchTableChoice("public", "orders")]);

        var plan = await new BatchTransferPlanner(new NoChecks()).PlanAsync(
            new BatchPlanInput(model, empty, request, new Dictionary<string, long>(), false), ProbeAsync, Ct);

        Assert.Equal(["customers", "orders"], plan.Units.SelectMany(u => u).Select(t => t.Source.Name));
        Assert.Contains(plan.Solutions, s => s.Code == "fk.not_validated");
        foreach (var table in plan.Units.SelectMany(u => u))
        {
            foreach (var change in new ISchemaChange[] { table.Create! }.Concat(table.Indexes).Concat(table.ForeignKeys))
            {
                var script = _connector.AdminActions.BuildSchemaScript(change, model.Dialect);
                Assert.True(script.IsSuccess, script.Error?.ToString());
                foreach (var statement in script.Value.Statements)
                {
                    await _target.SeedAsync(statement.Text);
                }
            }
        }

        // The key is there for new rows: an orphan is refused, although the existing ones would be accepted.
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => _target.SeedAsync("INSERT INTO orders (id, customer_id) VALUES (1000, 5)"));
    }

    private sealed class NoChecks : ISqlCheckTranslator
    {
        public string? Translate(string sourceDialect, string targetDialect, string expression, IReadOnlyList<string> columns) => null;
    }
}
