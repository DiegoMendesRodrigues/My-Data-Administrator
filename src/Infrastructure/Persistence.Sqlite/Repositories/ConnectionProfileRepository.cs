using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IConnectionProfileRepository"/>.</summary>
internal sealed class ConnectionProfileRepository(MdaDbContext db) : IConnectionProfileRepository
{
    public async Task<Result<ConnectionProfile>> GetAsync(ConnectionId id, CancellationToken cancellationToken)
    {
        var key = id.Value.ToString("D");
        var record = await db.ConnectionProfiles.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == key, cancellationToken);

        return record is null
            ? NotFound
            : ToDomain(record);
    }

    public async Task<Result<IReadOnlyList<ConnectionProfile>>> ListAsync(CancellationToken cancellationToken)
    {
        var records = await db.ConnectionProfiles.AsNoTracking().ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToArray();
    }

    public async Task<Result<Unit>> AddAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);

        db.ConnectionProfiles.Add(ToRecord(profile));
        return await SaveAsync(cancellationToken);
    }

    public async Task<Result<Unit>> UpdateAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var record = ToRecord(profile);
        var existing = await db.ConnectionProfiles.SingleOrDefaultAsync(x => x.Id == record.Id, cancellationToken);
        if (existing is null)
        {
            return NotFound;
        }

        // The creation time never changes.
        record.CreatedAtUtc = existing.CreatedAtUtc;
        db.Entry(existing).CurrentValues.SetValues(record);
        return await SaveAsync(cancellationToken);
    }

    public async Task<Result<Unit>> DeleteAsync(ConnectionId id, CancellationToken cancellationToken)
    {
        var key = id.Value.ToString("D");
        var existing = await db.ConnectionProfiles.SingleOrDefaultAsync(x => x.Id == key, cancellationToken);
        if (existing is null)
        {
            return NotFound;
        }

        db.ConnectionProfiles.Remove(existing);
        return await SaveAsync(cancellationToken);
    }

    private static Error NotFound => Error.NotFound("connection.not_found", "The connection profile does not exist.");

    private async Task<Result<Unit>> SaveAsync(CancellationToken cancellationToken)
    {
        return await db.TrySaveAsync("The connection profile could not be saved.", cancellationToken);
    }

    private static ConnectionProfileRecord ToRecord(ConnectionProfile p) => new()
    {
        Id = p.Id.Value.ToString("D"),
        Name = p.Name,
        ConnectorId = p.ConnectorId.Value,
        Environment = p.Environment.ToString(),
        AuthenticationKind = p.Authentication.ToString(),
        Endpoint = p.Endpoint,
        DatabaseOrCatalog = p.DatabaseOrCatalog,
        UserName = p.UserName,
        SecretProvider = p.Secret?.Provider,
        SecretKey = p.Secret?.Key,
        IsReadOnly = p.ReadOnly,
        RequireTls = p.RequireTls,
        ConnectTimeoutSeconds = p.ConnectTimeoutSeconds,
        GroupName = p.Group,
        ProviderOptions = p.ProviderOptions.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(p.ProviderOptions),
        NetworkRoute = NetworkRouteJson.Write(p.Route),
        CreatedAtUtc = UtcText.Format(p.CreatedAtUtc),
        UpdatedAtUtc = UtcText.Format(p.UpdatedAtUtc),
    };

    private static ConnectionProfile ToDomain(ConnectionProfileRecord r) =>
        ConnectionProfile.Restore(
            new ConnectionId(Guid.Parse(r.Id)),
            r.Name,
            new ConnectorId(r.ConnectorId),
            Enum.Parse<EnvironmentKind>(r.Environment),
            Enum.Parse<AuthenticationKind>(r.AuthenticationKind),
            r.Endpoint,
            r.DatabaseOrCatalog,
            r.UserName,
            r.SecretProvider is not null && r.SecretKey is not null ? new SecretReference(r.SecretProvider, r.SecretKey) : null,
            r.IsReadOnly,
            r.RequireTls,
            r.ConnectTimeoutSeconds,
            UtcText.Parse(r.CreatedAtUtc),
            UtcText.Parse(r.UpdatedAtUtc),
            r.GroupName,
            r.ProviderOptions is null ? null : System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(r.ProviderOptions),
            NetworkRouteJson.Read(r.NetworkRoute));
}
