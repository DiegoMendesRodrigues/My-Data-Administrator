using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.UnitTests.Domain;

public sealed class ConnectionProfileTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.FromHours(-3));

    private static Result<ConnectionProfile> Create(
        string name = "Local DB",
        string endpoint = "C:/data/app.db",
        int timeout = 15,
        EnvironmentKind environment = EnvironmentKind.Local,
        AuthenticationKind authentication = AuthenticationKind.None,
        string? database = null,
        string? user = null) =>
        ConnectionProfile.Create(
            name, new ConnectorId("sqlite"), environment, authentication, endpoint, database, user,
            secret: null, readOnly: false, requireTls: false, timeout, Now);

    private static Result<ConnectionProfile> WithOptions(IReadOnlyDictionary<string, string> options) =>
        ConnectionProfile.Create(
            "Nuvem", new ConnectorId("sqlite"), EnvironmentKind.Local, AuthenticationKind.None, "host", null, null,
            secret: null, readOnly: false, requireTls: false, 15, Now, providerOptions: options);

    [Fact]
    public void ProviderOptions_AreTrimmed_AndCopiedByDuplicate()
    {
        var profile = WithOptions(new Dictionary<string, string> { [" region "] = " sa-east-1 " }).Value;

        Assert.Equal("sa-east-1", profile.ProviderOptions["region"]);
        Assert.Equal("sa-east-1", profile.Duplicate("Copia", Now).Value.ProviderOptions["region"]);
    }

    [Theory]
    [InlineData("password", "connection.option_sensitive")]
    [InlineData("aws_secret_key", "connection.option_sensitive")]
    [InlineData("AccessToken", "connection.option_sensitive")]
    [InlineData("1abc", "connection.option_invalid")]
    [InlineData("a b", "connection.option_invalid")]
    public void ProviderOptions_RefuseSecretsAndBadNames(string key, string code)
    {
        var result = WithOptions(new Dictionary<string, string> { [key] = "x" });

        Assert.Equal(code, result.Error!.Code);
    }

    [Fact]
    public void ProviderOptions_AreLimitedInCountAndLength()
    {
        var many = Enumerable.Range(0, ConnectionProfile.MaxProviderOptions + 1).ToDictionary(i => "k" + i, _ => "v");
        var longValue = new Dictionary<string, string> { ["region"] = new string('x', ConnectionProfile.MaxProviderOptionValueLength + 1) };

        Assert.Equal("connection.options_too_many", WithOptions(many).Error!.Code);
        Assert.Equal("connection.option_invalid", WithOptions(longValue).Error!.Code);
    }

    [Fact]
    public void Create_TrimsInputAndStoresUtcTimestamps()
    {
        var profile = Create(name: "  Local DB  ", endpoint: "  C:/data/app.db ", database: "  ", user: " ana ").Value;

        Assert.NotEqual(Guid.Empty, profile.Id.Value);
        Assert.Equal("Local DB", profile.Name);
        Assert.Equal("C:/data/app.db", profile.Endpoint);
        Assert.Null(profile.DatabaseOrCatalog);
        Assert.Equal("ana", profile.UserName);
        Assert.Equal(TimeSpan.Zero, profile.CreatedAtUtc.Offset);
        Assert.Equal(Now.UtcDateTime, profile.CreatedAtUtc.UtcDateTime);
        Assert.False(profile.HasStoredSecret);
    }

    [Theory]
    [InlineData("", "connection.name_required")]
    [InlineData("   ", "connection.name_required")]
    public void Create_RejectsBlankName(string name, string code) =>
        Assert.Equal(code, Create(name: name).Error!.Code);

    [Fact]
    public void Create_RejectsTooLongName() =>
        Assert.Equal(
            "connection.name_too_long",
            Create(name: new string('a', ConnectionProfile.MaxNameLength + 1)).Error!.Code);

    [Fact]
    public void Create_RejectsBlankEndpoint() =>
        Assert.Equal("connection.endpoint_required", Create(endpoint: " ").Error!.Code);

    [Theory]
    [InlineData(0)]
    [InlineData(601)]
    public void Create_RejectsTimeoutOutOfRange(int timeout)
    {
        var result = Create(timeout: timeout);

        Assert.Equal("connection.timeout_out_of_range", result.Error!.Code);
        Assert.Equal(ErrorCategory.Validation, result.Error.Category);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(600)]
    public void Create_AcceptsTimeoutLimits(int timeout) => Assert.True(Create(timeout: timeout).IsSuccess);

    [Fact]
    public void Create_RejectsUndefinedEnums()
    {
        Assert.Equal("connection.environment_invalid", Create(environment: (EnvironmentKind)99).Error!.Code);
        Assert.Equal("connection.authentication_invalid", Create(authentication: (AuthenticationKind)99).Error!.Code);
    }

    [Fact]
    public void ReplaceSecret_UpdatesReferenceAndTimestamp()
    {
        var profile = Create().Value;
        var later = Now.AddMinutes(5);

        profile.ReplaceSecret(new SecretReference("os", "mda/1"), later);

        Assert.True(profile.HasStoredSecret);
        Assert.Equal(later.UtcDateTime, profile.UpdatedAtUtc.UtcDateTime);
    }

    [Fact]
    public void Restore_KeepsIdentifierAndRejectsInvalidState()
    {
        var id = ConnectionId.New();
        var restored = ConnectionProfile.Restore(
            id, "Prod", new ConnectorId("postgresql"), EnvironmentKind.Production, AuthenticationKind.UsernamePassword,
            "db.example:5432", "app", "svc", new SecretReference("os", "k"), true, true, 30, Now, Now);

        Assert.Equal(id, restored.Id);
        Assert.Throws<ArgumentException>(() => ConnectionProfile.Restore(
            id, "", new ConnectorId("postgresql"), EnvironmentKind.Production, AuthenticationKind.None,
            "x", null, null, null, false, false, 30, Now, Now));
    }

    [Fact]
    public void ToContext_CarriesSafetyFactsWithoutSecrets()
    {
        var profile = ConnectionProfile.Create(
            "Prod", new ConnectorId("sqlite"), EnvironmentKind.Production, AuthenticationKind.None, "x", "main",
            null, null, readOnly: true, requireTls: false, 10, Now).Value;

        var context = profile.ToContext();

        Assert.Equal(profile.Id, context.ConnectionId);
        Assert.Equal(EnvironmentKind.Production, context.Environment);
        Assert.True(context.ReadOnly);
        Assert.Equal("main", context.DatabaseOrCatalog);
    }

    [Fact]
    public void Group_IsTrimmedBlankIsNullAndLengthIsLimited()
    {
        Assert.Equal("Vendas", ConnectionProfile.Create(
            "a", new ConnectorId("sqlite"), EnvironmentKind.Local, AuthenticationKind.None, "x", null, null, null, false, false, 15, Now, "  Vendas ").Value.Group);
        Assert.Null(ConnectionProfile.Create(
            "a", new ConnectorId("sqlite"), EnvironmentKind.Local, AuthenticationKind.None, "x", null, null, null, false, false, 15, Now, "  ").Value.Group);
        Assert.Equal("connection.group_too_long", ConnectionProfile.Create(
            "a", new ConnectorId("sqlite"), EnvironmentKind.Local, AuthenticationKind.None, "x", null, null, null, false, false, 15, Now,
            new string('g', ConnectionProfile.MaxGroupLength + 1)).Error!.Code);
    }

    [Fact]
    public void Update_ChangesEditableFieldsButNotConnectorOrCreation()
    {
        var profile = Create().Value;
        var later = Now.AddHours(2);

        var result = profile.Update(" Prod ", EnvironmentKind.Production, AuthenticationKind.UsernamePassword, " db:1 ", " main ", " ana ",
            readOnly: true, requireTls: true, 60, " Ops ", later);

        Assert.True(result.IsSuccess);
        Assert.Equal(("Prod", EnvironmentKind.Production, "db:1", "main", "ana", true, 60, "Ops"),
            (profile.Name, profile.Environment, profile.Endpoint, profile.DatabaseOrCatalog, profile.UserName, profile.ReadOnly, profile.ConnectTimeoutSeconds, profile.Group));
        Assert.Equal("sqlite", profile.ConnectorId.Value);
        Assert.Equal(Now.ToUniversalTime(), profile.CreatedAtUtc);
        Assert.Equal(later.ToUniversalTime(), profile.UpdatedAtUtc);
    }

    [Fact]
    public void Update_InvalidInputLeavesProfileUnchanged()
    {
        var profile = Create().Value;

        var result = profile.Update("", EnvironmentKind.Production, AuthenticationKind.None, "x", null, null, true, true, 15, null, Now);

        Assert.Equal("connection.name_required", result.Error!.Code);
        Assert.Equal(("Local DB", EnvironmentKind.Local, false), (profile.Name, profile.Environment, profile.ReadOnly));
    }

    [Fact]
    public void Duplicate_HasNewIdNameAndNoSecret()
    {
        var profile = ConnectionProfile.Create(
            "Sales", new ConnectorId("pg"), EnvironmentKind.Production, AuthenticationKind.UsernamePassword, "db", "s", "ana",
            new SecretReference("memory", Guid.NewGuid().ToString()), true, true, 20, Now, "Vendas").Value;

        var copy = profile.Duplicate("Sales (copy)", Now.AddDays(1)).Value;

        Assert.NotEqual(profile.Id, copy.Id);
        Assert.Equal(("Sales (copy)", "pg", EnvironmentKind.Production, "db", "ana", true, 20, "Vendas"),
            (copy.Name, copy.ConnectorId.Value, copy.Environment, copy.Endpoint, copy.UserName, copy.ReadOnly, copy.ConnectTimeoutSeconds, copy.Group));
        Assert.Null(copy.Secret);
    }
}
