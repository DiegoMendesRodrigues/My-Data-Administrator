using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Queries;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="ISqlSnippetRepository"/>.</summary>
internal sealed class SqlSnippetRepository(MdaDbContext db) : ISqlSnippetRepository
{
    public async Task<Result<IReadOnlyList<UserSnippet>>> ListAsync(CancellationToken cancellationToken)
    {
        var records = await db.SqlSnippets.AsNoTracking()
            .OrderBy(x => x.Abbreviation).ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        return records.Select(r => new UserSnippet(Guid.Parse(r.Id), r.Abbreviation, r.Description, r.Body, r.Dialect, r.Enabled)).ToArray();
    }

    public async Task<Result<Unit>> SaveAsync(UserSnippet snippet, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snippet);
        var id = snippet.Id.ToString("D");
        var record = await db.SqlSnippets.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (record is null)
        {
            db.SqlSnippets.Add(record = new SqlSnippetRecord { Id = id });
        }

        record.Abbreviation = snippet.Abbreviation;
        record.Description = snippet.Description;
        record.Body = snippet.Body;
        record.Dialect = snippet.Dialect;
        record.Enabled = snippet.Enabled;
        return await db.TrySaveAsync("The template could not be saved.", cancellationToken);
    }

    public async Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var text = id.ToString("D");
        await db.SqlSnippets.Where(x => x.Id == text).ExecuteDeleteAsync(cancellationToken);
        return Unit.Value;
    }
}
