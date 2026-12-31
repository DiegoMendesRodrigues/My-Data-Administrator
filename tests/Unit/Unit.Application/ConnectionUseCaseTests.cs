using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Connections;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

public sealed class ConnectionUseCaseTests
{
    private readonly FakeConnector _connector = new("sqlite");
    private readonly InMemoryConnectionProfileRepository _profiles = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CreateConnectionUseCase CreateUseCase() => new(
        new FakeConnectorRegistry(_connector), _profiles, _secrets, _time,
        NullLogger<CreateConnectionUseCase>.Instance);

    private TestConnectionUseCase TestUseCase() => new(
        new FakeConnectorRegistry(_connector), _profiles, new StoreCredentialSource(_secrets), new DirectTransport(), NullLogger<TestConnectionUseCase>.Instance);

    private static CreateConnectionRequest Request(
        string connector = "SQLITE",
        string environment = "production",
        string authentication = "UsernamePassword",
        string name = "Sales",
        string? secret = "p@ss") =>
        new(name, connector, environment, authentication, "db.local:5432", "sales", "ana", secret,
            ReadOnly: true, RequireTls: true, ConnectTimeoutSeconds: 15);

    [Fact]
    public async Task Create_SavesProfileAndStoresSecretInSecretStore()
    {
        var result = await CreateUseCase().ExecuteAsync(Request(), Ct);

        Assert.True(result.IsSuccess);
        var dto = result.Value;
        Assert.Equal("sqlite", dto.ConnectorId);
        Assert.Equal("Production", dto.Environment);
        Assert.Equal("UsernamePassword", dto.Authentication);
        Assert.True(dto.HasStoredSecret);
        Assert.True(dto.ReadOnly);

        var saved = Assert.Single(_profiles.Items.Values);
        Assert.Equal(dto.Id, saved.Id.Value);
        Assert.Equal("p@ss", _secrets.Secrets[saved.Secret!]);
        Assert.Equal(_time.GetUtcNow(), saved.CreatedAtUtc);
    }

    [Fact]
    public async Task Create_AcceptsOnlyTheOptionsTheConnectorDeclares()
    {
        var accepted = await CreateUseCase().ExecuteAsync(
            Request(authentication: "None", secret: "") with { ProviderOptions = new Dictionary<string, string> { ["region"] = "sa-east-1" } }, Ct);
        var unknown = await CreateUseCase().ExecuteAsync(
            Request(authentication: "None", secret: "") with { ProviderOptions = new Dictionary<string, string> { ["tenant"] = "x" } }, Ct);
        var sensitive = await CreateUseCase().ExecuteAsync(
            Request(authentication: "None", secret: "") with { ProviderOptions = new Dictionary<string, string> { ["region"] = "x", ["password"] = "x" } }, Ct);

        Assert.Equal("sa-east-1", accepted.Value.ProviderOptions!["region"]);
        Assert.Equal("connection.option_unknown", unknown.Error!.Code);
        Assert.Equal("connection.option_unknown", sensitive.Error!.Code);
    }

    [Fact]
    public async Task Create_WithACloudIdentity_NeedsTls_AndAConnectorThatDeclaresIt()
    {
        var withoutTls = await CreateUseCase().ExecuteAsync(Request(authentication: "ExternalIdentity", secret: "") with { RequireTls = false }, Ct);
        var withTls = await CreateUseCase().ExecuteAsync(Request(authentication: "ExternalIdentity", secret: "") with { RequireTls = true }, Ct);

        Assert.Equal("connection.identity_requires_tls", withoutTls.Error!.Code);
        Assert.True(withTls.IsSuccess);
        Assert.Equal("ExternalIdentity", withTls.Value.Authentication);
    }

    [Fact]
    public async Task Create_WithoutSecret_StoresNothing()
    {
        var result = await CreateUseCase().ExecuteAsync(Request(authentication: "None", secret: ""), Ct);

        Assert.False(result.Value.HasStoredSecret);
        Assert.Empty(_secrets.Secrets);
    }

    [Theory]
    [InlineData("postgresql", "production", "None", "connection.connector_unknown")]
    [InlineData(" ", "production", "None", "connection.connector_unknown")]
    [InlineData("sqlite", "Bogus", "None", "connection.environment_invalid")]
    [InlineData("sqlite", "4", "None", "connection.environment_invalid")]
    [InlineData("sqlite", "Production", "Magic", "connection.authentication_invalid")]
    public async Task Create_RejectsInvalidRequestWithoutStoringSecret(
        string connector, string environment, string authentication, string code)
    {
        var result = await CreateUseCase().ExecuteAsync(Request(connector, environment, authentication), Ct);

        Assert.Equal(code, result.Error!.Code);
        Assert.Empty(_secrets.Secrets);
        Assert.Empty(_profiles.Items);
    }

    [Fact]
    public async Task Create_DomainValidationFailure_StoresNoSecret()
    {
        var result = await CreateUseCase().ExecuteAsync(Request(name: " "), Ct);

        Assert.Equal("connection.name_required", result.Error!.Code);
        Assert.Empty(_secrets.Secrets);
    }

    [Fact]
    public async Task Create_WhenSavingFails_RemovesStoredSecret()
    {
        _profiles.FailAddWith = new Error("storage.failed", "Disk full.", ErrorCategory.LocalStorage);

        var result = await CreateUseCase().ExecuteAsync(Request(), Ct);

        Assert.Equal("storage.failed", result.Error!.Code);
        Assert.Empty(_secrets.Secrets);
    }

    [Fact]
    public async Task Create_WhenSecretStoreFails_SavesNothing()
    {
        _secrets.FailStoreWith = new Error("secret.unavailable", "No keyring.", ErrorCategory.Dependency);

        var result = await CreateUseCase().ExecuteAsync(Request(), Ct);

        Assert.Equal("secret.unavailable", result.Error!.Code);
        Assert.Empty(_profiles.Items);
    }

    [Fact]
    public void CreateRequest_ToString_HidesSecret() =>
        Assert.DoesNotContain("p@ss", Request().ToString(), StringComparison.Ordinal);

    [Fact]
    public async Task List_ReturnsProfilesOrderedByName()
    {
        await CreateUseCase().ExecuteAsync(Request(name: "beta", secret: null), Ct);
        await CreateUseCase().ExecuteAsync(Request(name: "Alpha", secret: null), Ct);

        var listed = await new ListConnectionsUseCase(_profiles).ExecuteAsync(Ct);

        Assert.Equal(["Alpha", "beta"], listed.Value.Select(x => x.Name));
    }

    [Fact]
    public async Task Test_Success_UsesSecretLeaseAndDisposesIt()
    {
        var id = (await CreateUseCase().ExecuteAsync(Request(), Ct)).Value.Id;

        var result = await TestUseCase().ExecuteAsync(id, Ct);

        Assert.True(result.Value.Succeeded);
        Assert.Equal("fake-server", result.Value.ServerIdentity);
        Assert.Equal(12, result.Value.LatencyMilliseconds);
        Assert.Equal("p@ss", _connector.SecretSeenDuringTest);
        Assert.Equal("db.local:5432", _connector.LastOptions!.Endpoint);
        Assert.True(Assert.Single(_secrets.IssuedLeases).IsDisposed);
    }

    [Fact]
    public async Task Test_ConnectionFailure_IsNormalOutcome()
    {
        var id = (await CreateUseCase().ExecuteAsync(Request(), Ct)).Value.Id;
        _connector.TestResult = new Error("auth.failed", "Login failed.", ErrorCategory.Authentication);

        var result = await TestUseCase().ExecuteAsync(id, Ct);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.Succeeded);
        Assert.Equal("auth.failed", result.Value.ErrorCode);
        Assert.True(Assert.Single(_secrets.IssuedLeases).IsDisposed);
    }

    [Fact]
    public async Task Test_Cancellation_IsPropagated()
    {
        var id = (await CreateUseCase().ExecuteAsync(Request(), Ct)).Value.Id;
        _connector.TestResult = Result<ConnectionTestInfo>.Cancelled();

        var result = await TestUseCase().ExecuteAsync(id, Ct);

        Assert.True(result.IsCancelled);
    }

    private TestConnectionSettingsUseCase SettingsUseCase() => new(
        new FakeConnectorRegistry(_connector), _profiles, new StoreCredentialSource(_secrets), new DirectTransport(), _time, NullLogger<TestConnectionSettingsUseCase>.Instance);

    [Fact]
    public async Task TestSettings_UsesTheTypedPasswordAndSavesNothing()
    {
        var result = await SettingsUseCase().ExecuteAsync(Request(), null, Ct);

        Assert.True(result.Value.Succeeded);
        Assert.Equal(Request().SecretValue, _connector.SecretSeenDuringTest);
        Assert.Empty(_profiles.Items);
        Assert.Empty(_secrets.Secrets);
    }

    [Fact]
    public async Task TestSettings_WithoutPassword_UsesTheStoredOneOfTheEditedConnection()
    {
        var id = (await CreateUseCase().ExecuteAsync(Request(), Ct)).Value.Id;

        var result = await SettingsUseCase().ExecuteAsync(Request(secret: ""), id, Ct);

        Assert.True(result.Value.Succeeded);
        Assert.Equal(Request().SecretValue, _connector.SecretSeenDuringTest);
        Assert.All(_secrets.IssuedLeases, lease => Assert.True(lease.IsDisposed));
        Assert.Single(_secrets.Secrets);
    }

    [Fact]
    public async Task Test_UnknownProfile_Fails()
    {
        var result = await TestUseCase().ExecuteAsync(Guid.NewGuid(), Ct);

        Assert.Equal(ErrorCategory.NotFound, result.Error!.Category);
    }

    [Fact]
    public async Task Test_EmptyIdentifier_Fails() =>
        Assert.Equal("request.invalid_identifier", (await TestUseCase().ExecuteAsync(Guid.Empty, Ct)).Error!.Code);

    [Fact]
    public void ConnectionOptions_ToString_HidesSecret()
    {
        var profile = ConnectionProfile.Create(
            "x", new ConnectorId("sqlite"), EnvironmentKind.Local, AuthenticationKind.None, "e", null, null, null,
            false, false, 5, DateTimeOffset.UnixEpoch).Value;
        using var lease = new MyDataAdministrator.Security.SecretLease("hunter2".ToCharArray());

        var text = ConnectionOptions.FromProfile(profile, lease).ToString();

        Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
        Assert.Contains("HasSecret = True", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("evil.example:5432", "ana", "sa-east-1", false)]
    [InlineData("db.local:6543", "ana", "sa-east-1", false)]
    [InlineData("db.local:5432", "bia", "sa-east-1", false)]
    [InlineData("db.local:5432", "ana", "us-east-1", false)]
    [InlineData(" db.local:5432 ", "ana", "sa-east-1", true)]
    public async Task TheSavedPassword_GoesOnlyToTheServerAndUserItWasSavedFor(string endpoint, string user, string region, bool sent)
    {
        var saved = Request() with { ProviderOptions = new Dictionary<string, string> { ["region"] = "sa-east-1" } };
        var id = (await CreateUseCase().ExecuteAsync(saved, Ct)).Value.Id;
        var options = new Dictionary<string, string> { ["region"] = region };

        var tested = await SettingsUseCase().ExecuteAsync(
            Request(secret: "") with { Endpoint = endpoint, UserName = user, ProviderOptions = options, Name = "Other name", DatabaseOrCatalog = "other" }, id, Ct);
        var update = new UpdateConnectionUseCase(
            _profiles, new FakeConnectorRegistry(_connector), _secrets, _time, NullLogger<UpdateConnectionUseCase>.Instance);
        var edit = new UpdateConnectionRequest(
            id, "Other name", "Production", "UsernamePassword", endpoint, "other", user, SecretUpdate.Keep, null, true, true, 15, Group: null, ProviderOptions: options);
        var kept = await update.ExecuteAsync(edit, Ct);

        Assert.Equal(sent, tested.IsSuccess);
        Assert.Equal(sent, kept.IsSuccess);
        if (!sent)
        {
            Assert.Null(_connector.SecretSeenDuringTest);
            Assert.Equal("connection.secret_other_server", tested.Error!.Code);
            Assert.Equal("connection.secret_other_server", kept.Error!.Code);
            Assert.True((await update.ExecuteAsync(edit with { Secret = SecretUpdate.Replace, SecretValue = "new" }, Ct)).IsSuccess);
        }

        Assert.Equal(sent ? "p@ss" : "new", Assert.Single(_secrets.Secrets).Value);
    }
}
