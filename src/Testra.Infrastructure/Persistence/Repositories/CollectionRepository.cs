using Microsoft.EntityFrameworkCore;
using Testra.Application.Abstractions.Persistence;
using Testra.Domain.Entities;

namespace Testra.Infrastructure.Persistence.Repositories;

public sealed class CollectionRepository(TestraDbContext db) : ICollectionRepository
{
    public async Task<IReadOnlyList<Collection>> GetAllAsync(Guid workspaceId, CancellationToken cancellationToken = default) =>
        await db.Collections
            .AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(cancellationToken);

    public Task<Collection?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Collections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<Collection?> GetWithTreeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var collection = await db.Collections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (collection is null)
        {
            return null;
        }

        collection.Folders = await db.Folders.AsNoTracking()
            .Where(f => f.CollectionId == id)
            .OrderBy(f => f.SortOrder)
            .ToListAsync(cancellationToken);

        collection.Requests = await db.Requests.AsNoTracking()
            .Where(r => r.CollectionId == id)
            .OrderBy(r => r.SortOrder)
            .ToListAsync(cancellationToken);

        collection.Variables = await db.Variables.AsNoTracking()
            .Where(v => v.CollectionId == id)
            .ToListAsync(cancellationToken);

        return collection;
    }

    public async Task AddAsync(Collection collection, CancellationToken cancellationToken = default)
    {
        db.Collections.Add(collection);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task AddWithTreeAsync(Collection collection, CancellationToken cancellationToken = default)
    {
        db.Collections.Add(collection);
        db.Folders.AddRange(collection.Folders);
        db.Requests.AddRange(collection.Requests);
        db.Variables.AddRange(collection.Variables);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Collection collection, CancellationToken cancellationToken = default)
    {
        db.Collections.Update(collection);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await db.Requests.Where(r => r.CollectionId == id).ExecuteDeleteAsync(cancellationToken);
        await db.Folders.Where(f => f.CollectionId == id).ExecuteDeleteAsync(cancellationToken);
        await db.Variables.Where(v => v.CollectionId == id).ExecuteDeleteAsync(cancellationToken);
        await db.Collections.Where(c => c.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public Task<Folder?> GetFolderAsync(Guid folderId, CancellationToken cancellationToken = default) =>
        db.Folders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == folderId, cancellationToken);

    public async Task AddFolderAsync(Folder folder, CancellationToken cancellationToken = default)
    {
        db.Folders.Add(folder);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateFolderAsync(Folder folder, CancellationToken cancellationToken = default)
    {
        db.Folders.Update(folder);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteFolderAsync(Guid folderId, CancellationToken cancellationToken = default)
    {
        var allFolders = await db.Folders.Where(f => true).ToListAsync(cancellationToken);
        var toDelete = new HashSet<Guid> { folderId };
        bool grew;
        do
        {
            grew = false;
            foreach (var folder in allFolders.Where(f => f.ParentFolderId is not null && toDelete.Contains(f.ParentFolderId.Value)))
            {
                if (toDelete.Add(folder.Id))
                {
                    grew = true;
                }
            }
        } while (grew);

        await db.Requests.Where(r => r.FolderId != null && toDelete.Contains(r.FolderId.Value)).ExecuteDeleteAsync(cancellationToken);
        await db.Folders.Where(f => toDelete.Contains(f.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    public Task<ApiRequest?> GetRequestAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        db.Requests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);

    public async Task AddRequestAsync(ApiRequest request, CancellationToken cancellationToken = default)
    {
        db.Requests.Add(request);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateRequestAsync(ApiRequest request, CancellationToken cancellationToken = default)
    {
        db.Requests.Update(request);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteRequestAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        await db.Requests.Where(r => r.Id == requestId).ExecuteDeleteAsync(cancellationToken);
}
