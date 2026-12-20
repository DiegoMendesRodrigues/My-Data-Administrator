using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Editor;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IEditorDraftRepository"/>.</summary>
internal sealed class EditorDraftRepository(MdaDbContext db) : IEditorDraftRepository
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    public async Task<Result<IReadOnlyList<EditorDraft>>> ListAsync(ConnectionId connectionId, CancellationToken cancellationToken)
    {
        var key = connectionId.Value.ToString("D");
        var records = await db.EditorDrafts.AsNoTracking()
            .Where(x => x.ConnectionId == key)
            .OrderBy(x => x.SortOrder)
            .ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToArray();
    }

    public async Task<Result<Unit>> ReplaceAsync(
        ConnectionId connectionId, IReadOnlyList<EditorDraft> drafts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        var key = connectionId.Value.ToString("D");
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var existing = await db.EditorDrafts.Where(x => x.ConnectionId == key).ToListAsync(cancellationToken);
            var wanted = drafts.ToDictionary(d => d.Id.ToString("D"));

            db.EditorDrafts.RemoveRange(existing.Where(r => !wanted.ContainsKey(r.Id)));
            foreach (var draft in drafts)
            {
                var id = draft.Id.ToString("D");
                var record = existing.FirstOrDefault(r => r.Id == id);
                if (record is null)
                {
                    db.EditorDrafts.Add(ToRecord(draft));
                }
                else
                {
                    Copy(draft, record);
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException sqlite)
        {
            db.ChangeTracker.Clear();
            return new Error(
                "storage.write_failed",
                "The editor tabs could not be saved.",
                ErrorCategory.LocalStorage,
                $"SQLite error {sqlite.SqliteErrorCode}");
        }
    }

    private static void Copy(EditorDraft d, EditorDraftRecord r)
    {
        r.ConnectorId = d.ConnectorId;
        r.Title = d.Title;
        r.FilePath = d.FilePath;
        r.SqlText = d.SqlText;
        r.CaretOffset = d.CaretOffset;
        r.SortOrder = d.Order;
        r.UpdatedAtUtc = Format(d.UpdatedAtUtc);
    }

    private static EditorDraftRecord ToRecord(EditorDraft d)
    {
        var record = new EditorDraftRecord
        {
            Id = d.Id.ToString("D"),
            ConnectionId = d.ConnectionId.Value.ToString("D"),
            ConnectorId = d.ConnectorId,
            Title = d.Title,
            UpdatedAtUtc = Format(d.UpdatedAtUtc),
        };
        Copy(d, record);
        return record;
    }

    private static EditorDraft ToDomain(EditorDraftRecord r) => new(
        Guid.Parse(r.Id),
        new ConnectionId(Guid.Parse(r.ConnectionId)),
        r.ConnectorId,
        r.Title,
        r.FilePath,
        r.SqlText,
        r.CaretOffset,
        r.SortOrder,
        DateTimeOffset.ParseExact(
            r.UpdatedAtUtc, TimestampFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal));

    private static string Format(DateTimeOffset value) =>
        value.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);
}
