using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Connections;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Metadata;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Edit, duplicate and delete of profiles (RF-MDA-001) and DDL (RF-MDA-011).</summary>
public sealed class ConnectionManagementUseCaseTests
{
    private readonly InMemoryConnectionProfileRepository _profiles = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private UpdateConnectionUseCase UpdateUseCase() => new(_profiles, new FakeConnectorRegistry(new FakeConnector("sqlite")), _secrets, _time, NullLogger<UpdateConnectionUseCase>.Instance);

    private DuplicateConnectionUseCase DuplicateUseCase() => new(_profiles, _secrets, _time, NullLogger<DuplicateConnectionUseCase>.Instance);

    private DeleteConnectionUseCase DeleteUseCase() => new(_profiles, _secrets, _sessions, NullLogger<DeleteConnectionUseCase>.Instance);

    private async Task<ConnectionProfile> SavedAsync(string? secret = "old-pass", string? group = "Vendas")
    {
        var reference = secret is null ? null : (await _secrets.StoreAsync(secret.AsMemory(), Ct)).Value;
        var profile = ConnectionProfile.Create(
            "Sales", new ConnectorId("pg"), EnvironmentKind.Production, AuthenticationKind.UsernamePassword, "db:5432",
            "sales", "ana", reference, readOnly: true, requireTls: true, 15, DateTimeOffset.UnixEpoch, group).Value;
        _profiles.Items.Add(profile.Id, profile);
        return profile;
    }

    private static UpdateConnectionRequest Edit(
        ConnectionProfile profile, SecretUpdate secret = SecretUpdate.Keep, string? value = null, string name = "Sales EU", string? group = "Europa") =>
        new(profile.Id.Value, name, "Staging", "UsernamePassword", "db-eu:5432", "sales", "bia", secret, value,
            ReadOnly: false, RequireTls: true, ConnectTimeoutSeconds: 30, group);

    [Fact]
    public async Task Update_ChangesFieldsAndKeepsSecret()
    {
        var profile = await SavedAsync();
        var oldSecret = profile.Secret!;
        _time.Advance(TimeSpan.FromHours(1));

        // The password stays only with the server and user it was saved for.
        var edit = Edit(profile) with { Endpoint = profile.Endpoint, UserName = profile.UserName };
        var dto = (await UpdateUseCase().ExecuteAsync(edit, Ct)).Value;

        Assert.Equal(("Sales EU", "Staging", profile.Endpoint, profile.UserName, "Europa", 30, false), (dto.Name, dto.Environment, dto.Endpoint, dto.UserName, dto.Group, dto.ConnectTimeoutSeconds, dto.ReadOnly));
        Assert.Equal("pg", dto.ConnectorId);
        Assert.Equal(oldSecret, _profiles.Items[profile.Id].Secret);
        Assert.Equal("old-pass", _secrets.Secrets[oldSecret]);
        Assert.Equal(_time.GetUtcNow(), _profiles.Items[profile.Id].UpdatedAtUtc);
        Assert.Equal(DateTimeOffset.UnixEpoch, _profiles.Items[profile.Id].CreatedAtUtc);
    }

    [Fact]
    public async Task SetGroup_ChangesOnlyTheGroup_AndRefusesWhatIsNotValid()
    {
        var profile = await SavedAsync();
        var secret = profile.Secret;
        var useCase = new SetConnectionGroupUseCase(_profiles, _time);

        Assert.True((await useCase.ExecuteAsync(profile.Id.Value, "Europa", Ct)).IsSuccess);
        Assert.Equal(("Europa", "Sales", "db:5432", true, secret), (_profiles.Items[profile.Id].Group, profile.Name, profile.Endpoint, profile.ReadOnly, profile.Secret));

        Assert.True((await useCase.ExecuteAsync(profile.Id.Value, new string('x', ConnectionProfile.MaxGroupLength + 1), Ct)).IsFailure);
        Assert.Equal("Europa", _profiles.Items[profile.Id].Group);

        Assert.True((await useCase.ExecuteAsync(profile.Id.Value, "  ", Ct)).IsSuccess);
        Assert.Null(_profiles.Items[profile.Id].Group);

        Assert.True((await useCase.ExecuteAsync(Guid.Empty, "Europa", Ct)).IsFailure);
        Assert.True((await useCase.ExecuteAsync(Guid.NewGuid(), "Europa", Ct)).IsFailure);
    }

    [Fact]
    public async Task Update_ReplaceStoresNewSecretThenDeletesOld()
    {
        var profile = await SavedAsync();
        var oldSecret = profile.Secret!;

        await UpdateUseCase().ExecuteAsync(Edit(profile, SecretUpdate.Replace, "new-pass"), Ct);

        var newSecret = _profiles.Items[profile.Id].Secret!;
        Assert.NotEqual(oldSecret, newSecret);
        Assert.Equal("new-pass", _secrets.Secrets[newSecret]);
        Assert.False(_secrets.Secrets.ContainsKey(oldSecret));
    }

    [Fact]
    public async Task Update_ClearDeletesTheSecret()
    {
        var profile = await SavedAsync();
        var oldSecret = profile.Secret!;

        var dto = (await UpdateUseCase().ExecuteAsync(Edit(profile, SecretUpdate.Clear), Ct)).Value;

        Assert.False(dto.HasStoredSecret);
        Assert.Empty(_secrets.Secrets);
        Assert.False(_secrets.Secrets.ContainsKey(oldSecret));
    }

    [Fact]
    public async Task Update_FailedSaveDeletesNewSecretAndKeepsOld()
    {
        var profile = await SavedAsync();
        var oldSecret = profile.Secret!;
        _profiles.FailUpdateWith = new Error("storage.write_failed", "Disk full.", ErrorCategory.LocalStorage);

        var result = await UpdateUseCase().ExecuteAsync(Edit(profile, SecretUpdate.Replace, "new-pass"), Ct);

        Assert.Equal("storage.write_failed", result.Error!.Code);
        Assert.Equal(["old-pass"], _secrets.Secrets.Values);
        Assert.True(_secrets.Secrets.ContainsKey(oldSecret));
    }

    [Theory]
    [InlineData("", "Staging", SecretUpdate.Keep, null, "connection.name_required")]
    [InlineData("Ok", "Bogus", SecretUpdate.Keep, null, "connection.environment_invalid")]
    [InlineData("Ok", "Staging", SecretUpdate.Replace, "", "connection.secret_required")]
    public async Task Update_RejectsInvalidInputWithoutChanges(string name, string environment, SecretUpdate secret, string? value, string code)
    {
        var profile = await SavedAsync();

        var result = await UpdateUseCase().ExecuteAsync(Edit(profile, secret, value, name) with { Environment = environment }, Ct);

        Assert.Equal(code, result.Error!.Code);
        Assert.Equal("Sales", _profiles.Items[profile.Id].Name);
        Assert.Equal(0, _profiles.UpdateCount);
    }

    [Fact]
    public async Task Update_MissingProfileIsNotFound() =>
        Assert.Equal(ErrorCategory.NotFound, (await UpdateUseCase().ExecuteAsync(
            Edit(await SavedAsync()) with { Id = Guid.NewGuid() }, Ct)).Error!.Category);

    [Fact]
    public async Task Duplicate_CopiesSettingsAndSecretUnderNewReference()
    {
        var profile = await SavedAsync();

        var copy = (await DuplicateUseCase().ExecuteAsync(profile.Id.Value, "Sales (cópia)", Ct)).Value;

        Assert.NotEqual(profile.Id.Value, copy.Id);
        Assert.Equal(("Sales (cópia)", "pg", "Production", "db:5432", "Vendas", true), (copy.Name, copy.ConnectorId, copy.Environment, copy.Endpoint, copy.Group, copy.ReadOnly));
        var copied = _profiles.Items[new ConnectionId(copy.Id)].Secret!;
        Assert.NotEqual(profile.Secret, copied);
        Assert.Equal("old-pass", _secrets.Secrets[copied]);
        Assert.All(_secrets.IssuedLeases, lease => Assert.True(lease.IsDisposed));
    }

    [Fact]
    public async Task Duplicate_FailedSaveRemovesCopiedSecret()
    {
        var profile = await SavedAsync();
        _profiles.FailAddWith = new Error("storage.write_failed", "Disk full.", ErrorCategory.LocalStorage);

        var result = await DuplicateUseCase().ExecuteAsync(profile.Id.Value, "Copy", Ct);

        Assert.True(result.IsFailure);
        Assert.Single(_secrets.Secrets);
    }

    [Fact]
    public async Task Delete_RemovesProfileAndSecret()
    {
        var profile = await SavedAsync();

        Assert.True((await DeleteUseCase().ExecuteAsync(profile.Id.Value, Ct)).IsSuccess);

        Assert.Empty(_profiles.Items);
        Assert.Empty(_secrets.Secrets);
    }

    [Fact]
    public async Task Delete_IsRefusedWhileSessionsAreOpen()
    {
        var profile = await SavedAsync();
        _sessions.AddFor(profile.Id, new FakeConnector());

        var result = await DeleteUseCase().ExecuteAsync(profile.Id.Value, Ct);

        Assert.Equal(("connection.in_use", ErrorCategory.Conflict), (result.Error!.Code, result.Error.Category));
        Assert.Single(_profiles.Items);
        Assert.Single(_secrets.Secrets);
    }

    [Fact]
    public async Task Delete_MissingProfileIsNotFound() =>
        Assert.Equal(ErrorCategory.NotFound, (await DeleteUseCase().ExecuteAsync(Guid.NewGuid(), Ct)).Error!.Category);

    [Fact]
    public async Task CreateScript_ChecksCapabilityAndSession()
    {
        var connector = new FakeConnector();
        var useCase = new GetCreateScriptUseCase(_sessions);
        var supported = _sessions.Add(connector, false, new CapabilityDescriptor(CapabilityKeys.MetadataCreateScript, CapabilityState.Partial));
        var unsupported = _sessions.Add(connector, false, new CapabilityDescriptor(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported));

        Assert.Equal("CREATE TABLE t (id int);", (await useCase.ExecuteAsync(supported.Session.Descriptor.SessionId.Value, "table/t", Ct)).Value);
        Assert.True((await useCase.ExecuteAsync(unsupported.Session.Descriptor.SessionId.Value, "table/t", Ct)).IsUnsupported);
        Assert.Equal("session.not_found", (await useCase.ExecuteAsync(Guid.NewGuid(), "table/t", Ct)).Error!.Code);
        Assert.Equal("metadata.object_required", (await useCase.ExecuteAsync(supported.Session.Descriptor.SessionId.Value, " ", Ct)).Error!.Code);
    }
}
