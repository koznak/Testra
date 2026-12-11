using Testra.Domain.Entities;

namespace Testra.Application.Abstractions.Persistence;

public interface IHistoryRepository
{
    Task<IReadOnlyList<HistoryEntry>> GetRecentAsync(Guid workspaceId, int take = 100, CancellationToken cancellationToken = default, int skip = 0);

    Task AddAsync(HistoryEntry entry, CancellationToken cancellationToken = default);

    Task ClearAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    Task<HistoryEntry?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
}
