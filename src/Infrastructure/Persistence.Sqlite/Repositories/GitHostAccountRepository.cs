using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IGitHostAccountRepository"/>.</summary>
internal sealed class GitHostAccountRepository(MdaDbContext db) : IGitHostAccountRepository
{
    private const string Failed = "The account could not be saved.";

    public async Task<Result<IReadOnlyList<StoredGitHostAccount>>> ListAsync(CancellationToken cancellationToken)
    {
        var records = await db.GitHostAccounts.AsNoTracking().OrderBy(x => x.Login).ThenBy(x => x.Id).ToListAsync(cancellationToken);
        return records.Select(r => new StoredGitHostAccount(
            Guid.Parse(r.Id), r.Login, new SecretReference(r.SecretProvider, r.SecretKey), UtcText.Parse(r.CreatedAtUtc))).ToArray();
    }

    public async Task<Result<Unit>> SaveAsync(StoredGitHostAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        var id = account.Id.ToString("D");
        var record = await db.GitHostAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (record is null)
        {
            record = new GitHostAccountRecord { Id = id };
            db.GitHostAccounts.Add(record);
        }

        record.Login = account.Login;
        record.SecretProvider = account.Secret.Provider;
        record.SecretKey = account.Secret.Key;
        record.CreatedAtUtc = UtcText.Format(account.CreatedAtUtc);
        return await db.TrySaveAsync(Failed, cancellationToken);
    }

    public async Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var text = id.ToString("D");
        await db.GitHostAccounts.Where(x => x.Id == text).ExecuteDeleteAsync(cancellationToken);
        return Result.Success();
    }
}
