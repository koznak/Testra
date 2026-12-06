using Microsoft.EntityFrameworkCore;
using Testra.Application.Abstractions.Persistence;
using Testra.Domain.Entities;

namespace Testra.Infrastructure.Persistence.Repositories;

public sealed class HistoryRepository(TestraDbContext db) : IHistoryRepository
{
    public async Task<IReadOnlyList<HistoryEntry>> GetRecentAsync(
        Guid workspaceId,
        int take = 100,
        CancellationToken cancellationToken = default) =>
        await db.History.AsNoTracking()
            .Where(h => h.WorkspaceId == workspaceId)
            .OrderByDescending(h => h.ExecutedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(HistoryEntry entry, CancellationToken cancellationToken = default)
    {
        db.History.Add(entry);
        await db.SaveChangesAsync(cancellationToken);

        // Keep history bounded for lightweight footprint.
        var oldIds = await db.History.AsNoTracking()
            .Where(h => h.WorkspaceId == entry.WorkspaceId)
            .OrderByDescending(h => h.ExecutedAt)
            .Skip(500)
            .Select(h => h.Id)
            .ToListAsync(cancellationToken);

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
