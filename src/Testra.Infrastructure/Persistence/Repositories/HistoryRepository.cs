using Microsoft.EntityFrameworkCore;
using Testra.Application.Abstractions.Persistence;
using Testra.Domain.Entities;

namespace Testra.Infrastructure.Persistence.Repositories;

public sealed class HistoryRepository(TestraDbContext db) : IHistoryRepository
{
    public async Task<IReadOnlyList<HistoryEntry>> GetRecentAsync(
        Guid workspaceId,
        int take = 100,
        CancellationToken cancellationToken = default)
    {
        // SQLite EF provider cannot ORDER BY DateTimeOffset in SQL — sort on the client,
        // but never materialize the full snapshot column just to sort it.
        var keys = await db.History.AsNoTracking()
            .Where(h => h.WorkspaceId == workspaceId)
            .Select(h => new { h.Id, h.ExecutedAt })
            .ToListAsync(cancellationToken);

        var ids = keys
            .OrderByDescending(k => k.ExecutedAt)
            .Take(take)
            .Select(k => k.Id)
            .ToList();

        if (ids.Count == 0)
        {
            return [];
        }

        var items = await db.History.AsNoTracking()
            .Where(h => ids.Contains(h.Id))
            .ToListAsync(cancellationToken);

        // The list UI only needs metadata. Snapshots can be many megabytes each, so
        // cap what is carried in memory; the full snapshot is loaded on demand when
        // an entry is reopened.
        foreach (var item in items.Where(i => i.RequestSnapshotJson.Length > SnapshotListLimit))
        {
            item.RequestSnapshotJson = string.Empty;
        }

        return items
            .OrderByDescending(h => h.ExecutedAt)
            .ToList();
    }

    /// <summary>
    /// Snapshots larger than this are not returned with list queries.
    /// </summary>
    private const int SnapshotListLimit = 32_768;

    public async Task AddAsync(HistoryEntry entry, CancellationToken cancellationToken = default)
    {
        db.History.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        db.Entry(entry).State = EntityState.Detached;

        // Keep history bounded without loading every row into memory.
        var total = await db.History.AsNoTracking()
            .Where(h => h.WorkspaceId == entry.WorkspaceId)
            .CountAsync(cancellationToken);

        if (total <= 500)
        {
            return;
        }

        // SQLite cannot ORDER BY DateTimeOffset server-side: load ids+timestamps only.
        var keys = await db.History.AsNoTracking()
            .Where(h => h.WorkspaceId == entry.WorkspaceId)
            .Select(h => new { h.Id, h.ExecutedAt })
            .ToListAsync(cancellationToken);

        var oldIds = keys
            .OrderByDescending(k => k.ExecutedAt)
            .Skip(500)
            .Select(k => k.Id)
            .ToList();

        if (oldIds.Count > 0)
        {
            await db.History.Where(h => oldIds.Contains(h.Id)).ExecuteDeleteAsync(cancellationToken);
        }
    }

    public Task ClearAsync(Guid workspaceId, CancellationToken cancellationToken = default) =>
        db.History.Where(h => h.WorkspaceId == workspaceId).ExecuteDeleteAsync(cancellationToken);

    public Task<HistoryEntry?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.History.AsNoTracking().FirstOrDefaultAsync(h => h.Id == id, cancellationToken);
}
