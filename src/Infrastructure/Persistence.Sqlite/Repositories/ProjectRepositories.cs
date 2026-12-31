using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IProjectRepository"/>.</summary>
internal sealed class ProjectRepository(MdaDbContext db, TimeProvider time) : IProjectRepository
{
    private const string Failed = "The project could not be saved.";

    public async Task<Result<IReadOnlyList<ProjectDto>>> ListAsync(CancellationToken cancellationToken)
    {
        var records = await db.Projects.AsNoTracking().OrderByDescending(x => x.OpenedAtUtc).ToListAsync(cancellationToken);
        return records.Select(r => new ProjectDto(Guid.Parse(r.Id), r.Name, r.RootPath, UtcText.Parse(r.OpenedAtUtc))).ToArray();
    }

    public async Task<Result<Unit>> SaveAsync(ProjectDto project, CancellationToken cancellationToken)
    {
        var id = project.Id.ToString("D");
        var record = await db.Projects.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (record is null)
        {
            record = new ProjectRecord { Id = id, Name = project.Name, RootPath = project.RootPath, OpenedAtUtc = string.Empty };
            db.Projects.Add(record);
        }

        record.Name = project.Name;
        record.RootPath = project.RootPath;
        record.OpenedAtUtc = UtcText.Format(project.OpenedAtUtc);
        return await db.TrySaveAsync(Failed, cancellationToken);
    }

    public async Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken)
    {
        var text = id.ToString("D");
        await db.Projects.Where(x => x.Id == text).ExecuteDeleteAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyDictionary<string, ConnectionId>>> GetLinksAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var id = projectId.ToString("D");
        var records = await db.ProjectConnections.AsNoTracking().Where(x => x.ProjectId == id).ToListAsync(cancellationToken);
        return records.ToDictionary(r => r.Alias, r => new ConnectionId(Guid.Parse(r.ConnectionId)), StringComparer.Ordinal);
    }

    public async Task<Result<Unit>> SetLinkAsync(Guid projectId, string alias, ConnectionId? connectionId, CancellationToken cancellationToken)
    {
        var id = projectId.ToString("D");
        var record = await db.ProjectConnections.FirstOrDefaultAsync(x => x.ProjectId == id && x.Alias == alias, cancellationToken);
        if (connectionId is not { } connection)
        {
            if (record is not null)
            {
                db.ProjectConnections.Remove(record);
            }
        }
        else if (record is null)
        {
            db.ProjectConnections.Add(new ProjectConnectionRecord { ProjectId = id, Alias = alias, ConnectionId = connection.Value.ToString("D") });
        }
        else
        {
            record.ConnectionId = connection.Value.ToString("D");
        }

        return await db.TrySaveAsync(Failed, cancellationToken);
    }

    public async Task<Result<string?>> GetTrustedConfigurationAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var id = projectId.ToString("D");
        var record = await db.GitTrusts.AsNoTracking().FirstOrDefaultAsync(x => x.ProjectId == id, cancellationToken);
        return record?.ConfigHash;
    }

    public async Task<Result<Unit>> SetTrustedConfigurationAsync(Guid projectId, string? hash, CancellationToken cancellationToken)
    {
        var id = projectId.ToString("D");
        var record = await db.GitTrusts.FirstOrDefaultAsync(x => x.ProjectId == id, cancellationToken);
        if (hash is null)
        {
            if (record is not null)
            {
                db.GitTrusts.Remove(record);
            }
        }
        else if (record is null)
        {
            db.GitTrusts.Add(new GitTrustRecord { ProjectId = id, ConfigHash = hash, ApprovedAtUtc = UtcText.Format(time.GetUtcNow()) });
        }
        else
        {
            record.ConfigHash = hash;
            record.ApprovedAtUtc = UtcText.Format(time.GetUtcNow());
        }

        return await db.TrySaveAsync(Failed, cancellationToken);
    }
}

/// <summary>EF Core implementation of <see cref="IFavoriteRepository"/>.</summary>
internal sealed class FavoriteRepository(MdaDbContext db) : IFavoriteRepository
{
    public async Task<Result<IReadOnlyList<FavoriteDto>>> ListAsync(CancellationToken cancellationToken)
    {
        var records = await db.FavoriteObjects.AsNoTracking().OrderBy(x => x.Folder).ThenBy(x => x.Label).ToListAsync(cancellationToken);
        return records
            .Select(r => new FavoriteDto(
                Guid.Parse(r.Id), new ConnectionId(Guid.Parse(r.ConnectionId)), r.DatabaseName, r.ObjectId, r.Kind, r.DisplayName, r.Label, r.Folder))
            .ToArray();
    }

    public async Task<Result<Unit>> SaveAsync(FavoriteDto favorite, CancellationToken cancellationToken)
    {
        var id = favorite.Id.ToString("D");
        var record = await db.FavoriteObjects.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (record is null)
        {
            db.FavoriteObjects.Add(new FavoriteObjectRecord
            {
                Id = id,
                ConnectionId = favorite.ConnectionId.Value.ToString("D"),
                DatabaseName = favorite.Database,
                ObjectId = favorite.ObjectId,
                Kind = favorite.Kind,
                DisplayName = favorite.DisplayName,
                Label = favorite.Label,
                Folder = favorite.Folder,
            });
        }
        else
        {
            record.Label = favorite.Label;
            record.Folder = favorite.Folder;
        }

        return await db.TrySaveAsync("The favorite could not be saved.", cancellationToken);
    }

    public async Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken)
    {
        var text = id.ToString("D");
        await db.FavoriteObjects.Where(x => x.Id == text).ExecuteDeleteAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>EF Core implementation of <see cref="IScriptBookmarkRepository"/>.</summary>
internal sealed class ScriptBookmarkRepository(MdaDbContext db) : IScriptBookmarkRepository
{
    private const string Failed = "The bookmarks could not be saved.";

    public async Task<Result<IReadOnlyList<BookmarkDto>>> ListAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var id = projectId.ToString("D");
        var records = await db.ScriptBookmarks.AsNoTracking().Where(x => x.ProjectId == id)
            .OrderBy(x => x.RelativePath).ThenBy(x => x.Line)
            .ToListAsync(cancellationToken);
        return records.Select(r => new BookmarkDto(Guid.Parse(r.Id), projectId, r.RelativePath, r.Line, r.LineHash, r.Label)).ToArray();
    }

    public async Task<Result<Unit>> ReplaceFileAsync(
        Guid projectId, string path, IReadOnlyList<BookmarkDto> bookmarks, CancellationToken cancellationToken)
    {
        var id = projectId.ToString("D");
        var existing = await db.ScriptBookmarks.Where(x => x.ProjectId == id && x.RelativePath == path).ToListAsync(cancellationToken);
        db.ScriptBookmarks.RemoveRange(existing.Where(r => bookmarks.All(b => b.Id.ToString("D") != r.Id)));
        foreach (var bookmark in bookmarks)
        {
            var key = bookmark.Id.ToString("D");
            var record = existing.FirstOrDefault(r => r.Id == key);
            if (record is null)
            {
                record = new ScriptBookmarkRecord { Id = key, ProjectId = id, RelativePath = path, LineHash = string.Empty, Label = string.Empty };
                db.ScriptBookmarks.Add(record);
            }

            record.Line = bookmark.Line;
            record.LineHash = bookmark.LineHash;
            record.Label = bookmark.Label;
        }

        return await db.TrySaveAsync(Failed, cancellationToken);
    }

    public async Task<Result<Unit>> MoveAsync(Guid projectId, string from, string? to, CancellationToken cancellationToken)
    {
        var id = projectId.ToString("D");
        var folder = from + "/";
        var records = (await db.ScriptBookmarks.Where(x => x.ProjectId == id).ToListAsync(cancellationToken))
            .Where(r => r.RelativePath == from || r.RelativePath.StartsWith(folder, StringComparison.Ordinal));
        foreach (var record in records)
        {
            if (to is null)
            {
                db.ScriptBookmarks.Remove(record);
            }
            else
            {
                record.RelativePath = to + record.RelativePath[from.Length..];
            }
        }

        return await db.TrySaveAsync(Failed, cancellationToken);
    }
}
