using Testra.Domain.Entities;

namespace Testra.Application.Abstractions.Persistence;

public interface ICollectionRepository
{
    Task<IReadOnlyList<Collection>> GetAllAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    Task<Collection?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Collection?> GetWithTreeAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(Collection collection, CancellationToken cancellationToken = default);

    Task AddWithTreeAsync(Collection collection, CancellationToken cancellationToken = default);

    Task UpdateAsync(Collection collection, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Folder?> GetFolderAsync(Guid folderId, CancellationToken cancellationToken = default);

    Task AddFolderAsync(Folder folder, CancellationToken cancellationToken = default);

    Task UpdateFolderAsync(Folder folder, CancellationToken cancellationToken = default);

    Task DeleteFolderAsync(Guid folderId, CancellationToken cancellationToken = default);

    Task<ApiRequest?> GetRequestAsync(Guid requestId, CancellationToken cancellationToken = default);

    Task AddRequestAsync(ApiRequest request, CancellationToken cancellationToken = default);

    Task UpdateRequestAsync(ApiRequest request, CancellationToken cancellationToken = default);

    Task DeleteRequestAsync(Guid requestId, CancellationToken cancellationToken = default);
}
