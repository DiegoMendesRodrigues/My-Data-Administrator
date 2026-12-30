using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Connectors.Cassandra;
using MyDataAdministrator.Connectors.Couchbase;
using MyDataAdministrator.Connectors.CouchDb;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.Connectors.Redis;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>What the user management of the non-relational connectors shows and refuses (ADR-MDA-104).</summary>
public sealed class NonRelationalAccessPlanTests
{
    private const string Secret = "s3cret'pw";

    private static IAccessControlProvider Provider(string connector) => connector switch
    {
        "mongodb" => new MongoDbConnector(TimeProvider.System).AccessControl!,
        "ferretdb" => new FerretDbConnector(TimeProvider.System).AccessControl!,
        "redis" => new RedisConnector(TimeProvider.System).AccessControl!,
        "couchdb" => new CouchDbConnector(TimeProvider.System).AccessControl!,
        "couchbase" => new CouchbaseConnector(TimeProvider.System).AccessControl!,
        _ => new CassandraConnector(TimeProvider.System).AccessControl!,
    };

    [Theory]
    [InlineData("redis", ".")]
    [InlineData("couchdb", "..")]
    [InlineData("couchbase", "..")]
    public void ANameThatWouldChangeThePath_IsRefused(string connector, string name) =>
        Assert.True(Provider(connector).BuildScript([new AccessChange(AccessChangeKind.DropPrincipal, name, "user")], null).IsFailure);

    [Fact]
    public void CouchDbSecurity_OnlyOfARealDatabaseName() => Assert.True(Provider("couchdb").BuildScript(
        [new AccessChange(AccessChangeKind.GrantPrivilege, "ana", "user", ObjectType: "database", Object: "..", Privilege: "MEMBER")], null).IsFailure);

    [Theory]
    [InlineData("mongodb")]
    [InlineData("ferretdb")]
    [InlineData("redis")]
    [InlineData("couchdb")]
    [InlineData("couchbase")]
    [InlineData("cassandra")]
    public void ANewUser_NeverShowsItsPassword(string connector)
    {
        var plan = Provider(connector).BuildScript(
            [new AccessChange(AccessChangeKind.CreatePrincipal, "admin.ana", "user", Options: new PrincipalOptions(true), Password: new NewPassword(Secret))], null);

        Assert.True(plan.IsSuccess, plan.Error?.Message);
        Assert.All(plan.Value, s => Assert.DoesNotContain("s3cret", s.Masked, StringComparison.Ordinal));
        Assert.All(plan.Value, s => Assert.False(s.Transactional));
    }

    [Theory]
    [InlineData("mongodb")]
    [InlineData("redis")]
    [InlineData("couchdb")]
    [InlineData("couchbase")]
    [InlineData("cassandra")]
    public void ANameWithControlCharacters_IsRefused(string connector) => Assert.True(Provider(connector)
        .BuildScript([new AccessChange(AccessChangeKind.DropPrincipal, "a\nb", "user")], null).IsFailure);

    [Fact]
    public void Redis_DoesNotRemoveOneKeyPattern() => Assert.True(Provider("redis").BuildScript(
        [new AccessChange(AccessChangeKind.RevokePrivilege, "ana", ObjectType: "key", Object: "app:*", Privilege: "ACCESS")], null).IsFailure);
}
