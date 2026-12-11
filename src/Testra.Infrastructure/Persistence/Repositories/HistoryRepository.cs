using Microsoft.EntityFrameworkCore;
using Testra.Application.Abstractions.Persistence;
using Testra.Domain.Entities;

namespace Testra.Infrastructure.Persistence.Repositories;

public sealed class HistoryRepository(TestraDbContext db) : IHistoryRepository
{
    public async Task<IReadOnlyList<HistoryEntry>> GetRecentAsync(
        Guid workspaceId, int take = 100, CancellationToken cancellationToken = default, int skip = 0)
    {
        // SQLite sorts offsets chronologically using julianday, even for legacy rows
        // stored with different UTC offsets. The workspace key bounds the search.
        return await db.History.FromSqlInterpolated($"""
            SELECT Id, WorkspaceId, RequestId, RequestName, Method, Url, '' AS RequestSnapshotJson,
                   StatusCode, StatusReason, DurationMs, ResponseSizeBytes, ErrorMessage, ExecutedAt
            FROM History
            WHERE WorkspaceId = {workspaceId}
            ORDER BY julianday(ExecutedAt) DESC, Id DESC
            LIMIT {Math.Max(0, take)} OFFSET {Math.Max(0, skip)}
            """).AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task AddAsync(HistoryEntry entry, CancellationToken cancellationToken = default)
    {
        db.History.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        db.Entry(entry).State = EntityState.Detached;

        // Trim older rows in SQLite without materializing their keys or snapshots.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM History WHERE Id IN (
                SELECT Id FROM History WHERE WorkspaceId = {entry.WorkspaceId}
                ORDER BY julianday(ExecutedAt) DESC, Id DESC LIMIT -1 OFFSET 500
            )
            """, cancellationToken);
    }

    public Task ClearAsync(Guid workspaceId, CancellationToken cancellationToken = default) =>
        db.History.Where(h => h.WorkspaceId == workspaceId).ExecuteDeleteAsync(cancellationToken);

    public Task<HistoryEntry?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.History.AsNoTracking().FirstOrDefaultAsync(h => h.Id == id, cancellationToken);
}
