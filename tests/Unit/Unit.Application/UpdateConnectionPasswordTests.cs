using Microsoft.Extensions.Logging.Abstractions;
using MyDataAdministrator.Application.Connections;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

public sealed class UpdateConnectionPasswordTests
{
    private readonly InMemoryConnectionProfileRepository _profiles = new();
    private readonly InMemorySecretStore _secrets = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private UpdateConnectionPasswordUseCase UseCase() =>
        new(_profiles, _secrets, TimeProvider.System, NullLogger<UpdateConnectionPasswordUseCase>.Instance);

    private async Task<ConnectionProfile> AddAsync()
    {
        var old = (await _secrets.StoreAsync("antiga".AsMemory(), Ct)).Value;
        var profile = ConnectionProfile.Create(
            "Banco", new ConnectorId("postgresql"), EnvironmentKind.Test, AuthenticationKind.UsernamePassword, "localhost", "loja", "maria", old,
            false, false, 15, DateTimeOffset.UnixEpoch).Value;
        await _profiles.AddAsync(profile, Ct);
        return profile;
    }

    [Fact]
    public async Task ReplacesOnlyTheSecret_AndDeletesTheOldOne()
    {
        var profile = await AddAsync();

        var result = await UseCase().ExecuteAsync(profile.Id.Value, "maria", "nova", Ct);

        Assert.True(result.IsSuccess);
        var saved = (await _profiles.GetAsync(profile.Id, Ct)).Value;
        Assert.Equal("loja", saved.DatabaseOrCatalog);
        Assert.Equal("nova", _secrets.Secrets[saved.Secret!]);
        Assert.Single(_secrets.Secrets);
    }

    [Fact]
    public async Task RefusesWhenTheProfileNowSignsInAsAnotherUser()
    {
        var profile = await AddAsync();

        var result = await UseCase().ExecuteAsync(profile.Id.Value, "joao", "nova", Ct);

        Assert.Equal("connection.password_other_user", result.Error!.Code);
        Assert.Equal(["antiga"], _secrets.Secrets.Values);
    }
}
