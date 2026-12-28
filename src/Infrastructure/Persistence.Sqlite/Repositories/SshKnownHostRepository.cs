using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="ISshKnownHostRepository"/>.</summary>
internal sealed class SshKnownHostRepository(MdaDbContext db) : ISshKnownHostRepository
{
    public async Task<Result<SshKnownHost?>> GetAsync(string host, int port, CancellationToken cancellationToken)
    {
        var key = Normalize(host);
        var record = await db.SshKnownHosts.AsNoTracking().SingleOrDefaultAsync(x => x.Host == key && x.Port == port, cancellationToken);
        return Result<SshKnownHost?>.Success(record is null ? null : ToContract(record));
    }

    public async Task<Result<IReadOnlyList<SshKnownHost>>> ListAsync(CancellationToken cancellationToken)
    {
        var records = await db.SshKnownHosts.AsNoTracking().OrderBy(x => x.Host).ThenBy(x => x.Port).ToListAsync(cancellationToken);
        return records.Select(ToContract).ToArray();
    }

    public async Task<Result<Unit>> AddAsync(SshKnownHost host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);

        var key = Normalize(host.Host);
        if (await db.SshKnownHosts.AnyAsync(x => x.Host == key && x.Port == host.Port, cancellationToken))
        {
            // Never replaced here: a changed key is removed by the user first.
            return Result.Success();
        }

        db.SshKnownHosts.Add(new SshKnownHostRecord
        {
            Host = key,
            Port = host.Port,
            Algorithm = host.Algorithm,
            Sha256 = host.Sha256,
            AddedAtUtc = UtcText.Format(host.AddedAtUtc),
        });
        return await db.TrySaveAsync("The server key could not be saved.", cancellationToken);
    }

    public async Task<Result<Unit>> RemoveAsync(string host, int port, CancellationToken cancellationToken)
    {
        var key = Normalize(host);
        var record = await db.SshKnownHosts.SingleOrDefaultAsync(x => x.Host == key && x.Port == port, cancellationToken);
        if (record is null)
        {
            return Result.Success();
        }

        db.SshKnownHosts.Remove(record);
        return await db.TrySaveAsync("The server key could not be removed.", cancellationToken);
    }

    private static string Normalize(string host) => host.Trim().ToLowerInvariant();

    private static SshKnownHost ToContract(SshKnownHostRecord r) => new(r.Host, r.Port, r.Algorithm, r.Sha256, UtcText.Parse(r.AddedAtUtc));
}
