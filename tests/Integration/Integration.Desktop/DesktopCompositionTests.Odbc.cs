using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>
/// The generic ODBC connector (ADR-MDA-090) through the real helper process. <c>MDA_TEST_ODBC</c> is a connection string,
/// <c>DRIVER={name};Key=Value;Uid=...;Pwd=...</c>, of a server where a table can be created.
/// </summary>
public sealed partial class DesktopCompositionTests
{
    private async Task<IReadOnlyList<DatabaseObject>> ChildrenAsync(Guid session, string? parent) =>
        (await RunAsync<IListMetadataUseCase, Result<IReadOnlyList<DatabaseObject>>>(u =>
            u.ExecuteAsync(session, new MetadataQuery(parent, null, null, 10_000, null), Ct))).Value;

    [Fact]
    public async Task Odbc_RunsAndBrowsesThroughTheHelper()
    {
        var variable = Environment.GetEnvironmentVariable("MDA_TEST_ODBC");
        if (string.IsNullOrWhiteSpace(variable))
        {
            Assert.Skip("MDA_TEST_ODBC is not set: no ODBC driver to test against.");
        }

        var endpoint = string.Empty;
        var (user, password) = (string.Empty, string.Empty);
        var attributes = new List<string>();
        foreach (var pair in variable!.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            var (key, value) = (pair[..equals], pair[(equals + 1)..]);
            switch (key.ToUpperInvariant())
            {
                case "DRIVER": endpoint = "DRIVER=" + value.Trim('{', '}'); break;
                case "UID": user = value; break;
                case "PWD": password = value; break;
                default: attributes.Add(pair); break;
            }
        }

        await UseMemorySecretsAsync();
        var request = new CreateConnectionRequest(
            "odbc", "odbc", "Local", user.Length == 0 ? "None" : "UsernamePassword", endpoint, null,
            user.Length == 0 ? null : user, password.Length == 0 ? null : password, false, false, 30,
            ProviderOptions: new Dictionary<string, string> { ["attributes"] = string.Join(';', attributes) });
        var id = await CreateTunnelledAsync(request);
        var session = await OpenTunnelledAsync(id);

        var table = "mda_odbc_" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            var created = await QueryAsync(session, $"CREATE TABLE {table} (id int, name varchar(20))");
            Assert.True(created.IsSuccess && created.Value.Succeeded, created.IsFailure ? created.Error.Message : created.Value.ErrorCode);
            Assert.True((await QueryAsync(session, $"INSERT INTO {table} VALUES (1, 'ana'), (2, 'bia')")).Value.Succeeded);
            var read = await QueryAsync(session, $"SELECT name FROM {table} ORDER BY id");
            Assert.True(read.Value.Succeeded, read.Value.ErrorCode);
            var roots = await ChildrenAsync(session, null);
            var schema = roots.First(o => o.Kind == DatabaseObjectKind.Schema && o.Name is "dbo" or "public");
            var found = (await ChildrenAsync(session, schema.Id)).Single(o => o.Name == table);
            Assert.Equal(["id", "name"], (await ChildrenAsync(session, found.Id)).Select(c => c.Name));
            var page = await RunAsync<IBrowseTableDataUseCase, Result<DataPageDto>>(u => u.ExecuteAsync(
                new BrowseTableRequest(session, found.Id, null, [new BrowseSort("id", false)], [], 1, null, 1), Ct));
            Assert.True(page.IsSuccess, page.Error?.Message);
            Assert.Equal("bia", Assert.Single(page.Value.Page.Rows)[1]);

            var failed = await QueryAsync(session, "SELECT * FROM mda_missing_table");
            Assert.False(failed.Value.Succeeded);
            Assert.StartsWith("odbc.", failed.Value.ErrorCode, StringComparison.Ordinal);
        }
        finally
        {
            await QueryAsync(session, $"DROP TABLE {table}");
            await RunAsync<ICloseSessionUseCase, Result<Unit>>(u => u.ExecuteAsync(session, Ct));
        }
    }
}
