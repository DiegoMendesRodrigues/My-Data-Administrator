using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.UnitTests.Application.Fakes;

internal sealed class InMemoryConnectionProfileRepository : IConnectionProfileRepository
{
    public Dictionary<ConnectionId, ConnectionProfile> Items { get; } = [];

    public Error? FailAddWith { get; set; }

    public Task<Result<ConnectionProfile>> GetAsync(ConnectionId id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.TryGetValue(id, out var profile)
            ? Result<ConnectionProfile>.Success(profile)
            : Result<ConnectionProfile>.Failure(Error.NotFound("connection.not_found", "Not found.")));

    public Task<Result<IReadOnlyList<ConnectionProfile>>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<ConnectionProfile>>.Success(Items.Values.ToArray()));

    public Task<Result<Unit>> AddAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        if (FailAddWith is not null)
        {
            return Task.FromResult(Result.Failure(FailAddWith));
        }

        Items.Add(profile.Id, profile);
        return Task.FromResult(Result.Success());
    }

    public Error? FailUpdateWith { get; set; }

    public int UpdateCount { get; private set; }

    public Task<Result<Unit>> UpdateAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        if (FailUpdateWith is not null)
        {
            return Task.FromResult(Result.Failure(FailUpdateWith));
        }

        if (!Items.ContainsKey(profile.Id))
        {
            return Task.FromResult(Result.Failure(Error.NotFound("connection.not_found", "Not found.")));
        }

        UpdateCount++;
        Items[profile.Id] = profile;
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> DeleteAsync(ConnectionId id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Remove(id) ? Result.Success() : Result.Failure(Error.NotFound("connection.not_found", "Not found.")));
}

internal sealed class InMemorySecretStore : ISecretStore
{
    public Dictionary<SecretReference, string> Secrets { get; } = [];

    public List<SecretLease> IssuedLeases { get; } = [];

    public Error? FailStoreWith { get; set; }

    public Task<Result<SecretReference>> StoreAsync(ReadOnlyMemory<char> secret, CancellationToken cancellationToken)
    {
        if (FailStoreWith is not null)
        {
            return Task.FromResult(Result<SecretReference>.Failure(FailStoreWith));
        }

        var reference = new SecretReference("memory", Guid.NewGuid().ToString());
        Secrets[reference] = new string(secret.Span);
        return Task.FromResult(Result<SecretReference>.Success(reference));
    }

    public Task<Result<SecretLease>> AcquireAsync(SecretReference reference, CancellationToken cancellationToken)
    {
        if (!Secrets.TryGetValue(reference, out var value))
        {
            return Task.FromResult(Result<SecretLease>.Failure(Error.NotFound("secret.not_found", "Missing.")));
        }

        var lease = new SecretLease(value.ToCharArray());
        IssuedLeases.Add(lease);
        return Task.FromResult(Result<SecretLease>.Success(lease));
    }

    public Task<Result<Unit>> DeleteAsync(SecretReference reference, CancellationToken cancellationToken)
    {
        Secrets.Remove(reference);
        return Task.FromResult(Result.Success());
    }
}

internal sealed class FixedStatementClassifier : IStatementClassifier
{
    public StatementIntent Intent { get; set; } = StatementIntent.Read;

    public StatementIntent Classify(string connectorId, string commandText) => Intent;
}
